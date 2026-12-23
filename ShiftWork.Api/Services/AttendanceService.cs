using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IAttendanceService
    {
        /// <summary>Who should have clocked in or out by now and has not.</summary>
        Task<AttendanceNowDto> GetNowAsync(string companyId);

        /// <summary>Tells each of them once, on their phone. Returns how many were told.</summary>
        Task<int> RemindAsync(string companyId);
    }

    public class AttendanceService : IAttendanceService
    {
        // After a restart, or on the day this is turned on, old shifts are not worth a reminder.
        private static readonly TimeSpan TooLate = TimeSpan.FromHours(1);
        private const int DefaultOpenLimitHours = 12;

        private readonly ShiftWorkContext _context;
        private readonly IWorkedTimeService _workedTime;
        private readonly IPlannedShiftService _planned;
        private readonly ICompanySettingsService _settings;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly PushNotificationService _push;
        private readonly TimeProvider _time;
        private readonly ILogger<AttendanceService> _logger;

        public AttendanceService(ShiftWorkContext context, IWorkedTimeService workedTime, IPlannedShiftService planned, ICompanySettingsService settings,
            ICompanyTimeZoneService companyZone, PushNotificationService push, TimeProvider time, ILogger<AttendanceService> logger)
        {
            _context = context;
            _workedTime = workedTime;
            _planned = planned;
            _settings = settings;
            _companyZone = companyZone;
            _push = push;
            _time = time;
            _logger = logger;
        }

        private sealed record Site(string Name, TimeZoneInfo Zone);

        /// <param name="Key">Identifies the shift, so a person is told once about it.</param>
        private sealed record Gap(string Kind, int PersonId, DateTime Key, DateTime Since, int? LocationId, bool Planned);

        public async Task<AttendanceNowDto> GetNowAsync(string companyId)
        {
            var settings = await _settings.GetOrCreateSettings(companyId);
            var (sites, companyZone) = await LoadSitesAsync(companyId);
            var grace = TimeSpan.FromMinutes(Math.Max(0, settings.GracePeriodLateClockIn));
            var remindersOn = RemindersOn(settings);
            var planned = await LoadPlannedAsync(companyId);
            var gaps = (await FindAsync(companyId, planned)).Where(g => Now >= DueAt(g, grace, settings)).ToList();
            if (gaps.Count == 0) return new AttendanceNowDto(Array.Empty<MissingPunchDto>(), Array.Empty<MissingPunchDto>(), remindersOn);

            var ids = gaps.Select(g => g.PersonId).Distinct().ToList();
            var people = await _context.Persons.AsNoTracking().Where(p => p.CompanyId == companyId && ids.Contains(p.PersonId))
                .Select(p => new { p.PersonId, p.Name, p.PhoneNumber }).ToDictionaryAsync(p => p.PersonId);
            var phones = (await _context.DeviceTokens.Where(d => d.CompanyId == companyId && ids.Contains(d.PersonId)).Select(d => d.PersonId).Distinct().ToListAsync()).ToHashSet();
            var told = await LoadRemindersAsync(companyId, ids);

            List<MissingPunchDto> Of(string kind) => gaps.Where(g => g.Kind == kind).OrderBy(g => g.Since).Select(g => new MissingPunchDto(
                g.PersonId, people[g.PersonId].Name, people[g.PersonId].PhoneNumber, g.LocationId,
                g.LocationId is { } id && sites.TryGetValue(id, out var site) ? site.Name : null,
                g.Since, g.Planned, phones.Contains(g.PersonId),
                told.FirstOrDefault(r => r.Delivered && r.PersonId == g.PersonId && r.Kind == kind && r.ShiftAt == g.Key) is { } sent ? DateTime.SpecifyKind(sent.SentAt, DateTimeKind.Utc) : null)).ToList();
            return new AttendanceNowDto(Of(ClockReminder.ClockIn), Of(ClockReminder.ClockOut), remindersOn);
        }

        public async Task<int> RemindAsync(string companyId)
        {
            var settings = await _settings.GetOrCreateSettings(companyId);
            if (!RemindersOn(settings)) return 0;

            var (sites, companyZone) = await LoadSitesAsync(companyId);
            var wait = TimeSpan.FromMinutes(settings.ClockReminderMinutes);
            var planned = await LoadPlannedAsync(companyId);
            // Reading everybody's punches is the expensive part, and most minutes nobody can be due.
            if (!await AnyoneCanBeDueAsync(companyId, planned, wait, settings)) return 0;

            var due = (await FindAsync(companyId, planned))
                .Where(g => Now >= DueAt(g, wait, settings) && Now < DueAt(g, wait, settings) + TooLate).ToList();
            if (due.Count == 0) return 0;

            var told = await LoadRemindersAsync(companyId, due.Select(g => g.PersonId).Distinct().ToList());
            var sent = 0;
            foreach (var gap in due.Where(g => !told.Any(r => r.PersonId == g.PersonId && r.Kind == g.Kind && r.ShiftAt == g.Key)))
            {
                var reminder = new ClockReminder { CompanyId = companyId, PersonId = gap.PersonId, Kind = gap.Kind, ShiftAt = gap.Key, SentAt = Now };
                _context.ClockReminders.Add(reminder);
                try { await _context.SaveChangesAsync(); }
                catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    // Another copy of the API got here first.
                    _context.Entry(reminder).State = EntityState.Detached;
                    _logger.LogInformation(ex, "Reminder for person {PersonId} already written.", gap.PersonId);
                    continue;
                }

                reminder.Delivered = await SendAsync(companyId, gap, sites, companyZone);
                await _context.SaveChangesAsync();
                if (reminder.Delivered) sent++;
            }
            return sent;
        }

        private DateTime Now => _time.GetUtcNow().UtcDateTime;

        private static bool RemindersOn(CompanySettings settings) => settings.ClockReminderMinutes > 0 && settings.PushNotificationsEnabled;

        private static TimeSpan OpenLimit(CompanySettings settings) =>
            TimeSpan.FromHours(settings.AutoClockOutAfter > 0 ? settings.AutoClockOutAfter : DefaultOpenLimitHours);

        /// <summary>Without a planned end, the last useful moment is an hour before the system clocks the person out.</summary>
        private static DateTime DueAt(Gap gap, TimeSpan wait, CompanySettings settings) =>
            gap.Planned ? gap.Since + wait : gap.Since + OpenLimit(settings) - TimeSpan.FromHours(1);

        private Task<IReadOnlyList<PlannedShift>> LoadPlannedAsync(string companyId)
        {
            var today = DateOnly.FromDateTime(Now);
            return _planned.GetAsync(companyId, today.AddDays(-2), today.AddDays(1));
        }

        private async Task<bool> AnyoneCanBeDueAsync(string companyId, IReadOnlyList<PlannedShift> planned, TimeSpan wait, CompanySettings settings)
        {
            bool InWindow(DateTime? at) => at is { } t && Now >= t + wait && Now < t + wait + TooLate;
            if (planned.Any(p => InWindow(p.ExpectedUtc) || InWindow(p.EndUtc))) return true;

            var opened = Now - OpenLimit(settings);
            return await _context.ShiftEvents.AnyAsync(e => e.CompanyId == companyId && e.EventType == PunchTypes.ClockIn
                && e.EventDate > opened && e.EventDate <= opened + TooLate);
        }

        private async Task<List<Gap>> FindAsync(string companyId, IReadOnlyList<PlannedShift> planned)
        {
            var today = DateOnly.FromDateTime(Now);
            var worked = (await _workedTime.GetAsync(companyId, today.AddDays(-2), today.AddDays(1)))
                .ToLookup(s => s.Shift.PersonId);

            var gaps = planned
                .Where(p => p.ExpectedUtc <= Now && Now < p.EndUtc)
                .Where(p => !worked[p.PersonId].Any(s => Covers(s.Shift, p.ExpectedUtc!.Value)))
                .Select(p => new Gap(ClockReminder.ClockIn, p.PersonId, p.ExpectedUtc!.Value, p.ExpectedUtc.Value, p.LocationId, true))
                .ToList();

            var active = await ActivePeopleAsync(companyId);
            foreach (var open in worked.SelectMany(p => p).Where(s => s.Shift.State == WorkedShiftState.Open && active.Contains(s.Shift.PersonId)))
            {
                var since = open.Shift.InUtc!.Value;
                var shifts = planned.Where(p => p.PersonId == open.Shift.PersonId && p.StartUtc <= Now && p.EndUtc > since).ToList();
                if (shifts.Any(p => p.EndUtc > Now)) continue;
                gaps.Add(shifts.Count > 0
                    ? new Gap(ClockReminder.ClockOut, open.Shift.PersonId, since, shifts.Max(p => p.EndUtc), open.LocationId, true)
                    : new Gap(ClockReminder.ClockOut, open.Shift.PersonId, since, since, open.LocationId, false));
            }
            return gaps;
        }

        /// <summary>Worked at any moment after the start. An unfinished shift only counts for the punch it has.</summary>
        private static bool Covers(WorkedShift shift, DateTime start) =>
            shift.State == WorkedShiftState.Open || (shift.OutUtc ?? shift.InUtc) > start || shift.InUtc >= start;

        private async Task<HashSet<int>> ActivePeopleAsync(string companyId) =>
            (await _context.Persons.Where(p => p.CompanyId == companyId && p.Status == "Active").Select(p => p.PersonId).ToListAsync()).ToHashSet();

        private async Task<bool> SendAsync(string companyId, Gap gap, Dictionary<int, Site> sites, TimeZoneInfo companyZone)
        {
            var site = gap.LocationId is { } id ? sites.GetValueOrDefault(id) : null;
            var at = TimeZoneInfo.ConvertTimeFromUtc(gap.Since, site?.Zone ?? companyZone);
            var template = gap.Kind == ClockReminder.ClockIn ? (site == null ? "clock_in_reminder" : "clock_in_reminder_site")
                : gap.Planned ? "clock_out_reminder" : "clock_out_reminder_unplanned";
            return await _push.SendLocalizedNotificationAsync(companyId, new List<int> { gap.PersonId }, template,
                lang => new Dictionary<string, string>
                {
                    { "time", at.ToString("h:mm tt", CultureInfo.GetCultureInfo(lang == "es" ? "es-US" : "en-US")) },
                    { "site", site?.Name ?? string.Empty }
                },
                new Dictionary<string, object> { { "type", "clock_reminder" }, { "kind", gap.Kind } });
        }

        private Task<List<ClockReminder>> LoadRemindersAsync(string companyId, List<int> people)
        {
            var from = Now.AddDays(-3);
            return _context.ClockReminders.AsNoTracking()
                .Where(r => r.CompanyId == companyId && people.Contains(r.PersonId) && r.ShiftAt >= from).ToListAsync();
        }

        private async Task<(Dictionary<int, Site> Sites, TimeZoneInfo CompanyZone)> LoadSitesAsync(string companyId)
        {
            var companyZone = await _companyZone.GetAsync(companyId);
            var sites = await _context.Locations.AsNoTracking().Where(l => l.CompanyId == companyId).Select(l => new { l.LocationId, l.Name, l.TimeZone }).ToListAsync();
            return (sites.ToDictionary(l => l.LocationId, l => new Site(l.Name, LineupTime.TryResolve(l.TimeZone, out var zone) ? zone : companyZone)), companyZone);
        }
    }
}
