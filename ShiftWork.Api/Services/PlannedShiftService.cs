using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <param name="Day">The local day it starts.</param>
    /// <param name="EndUtc">Earlier than planned if the last hours are off.</param>
    /// <param name="ExpectedUtc">When the person has to be there: later than the start if the first hours are off, null if all of it is.</param>
    public sealed record PlannedShift(int PersonId, DateOnly Day, DateTime StartUtc, DateTime EndUtc, int? LocationId, DateTime? ExpectedUtc);

    public interface IPlannedShiftService
    {
        /// <summary>Published shifts of active people that start between two local days, both included.</summary>
        Task<IReadOnlyList<PlannedShift>> GetAsync(string companyId, DateOnly fromDay, DateOnly toDay);

        /// <summary>When each person cannot come, between two wall-clock moments.</summary>
        Task<ILookup<int, TimeOffWindow>> AwayAsync(string companyId, DateTime from, DateTime to);
    }

    public class PlannedShiftService : IPlannedShiftService
    {
        // Long enough for a sick leave reported on its first day.
        internal const int LeaveLookbackDays = 60;

        private readonly ShiftWorkContext _context;
        private readonly ICompanyTimeZoneService _companyZone;

        public PlannedShiftService(ShiftWorkContext context, ICompanyTimeZoneService companyZone)
        {
            _context = context;
            _companyZone = companyZone;
        }

        public async Task<IReadOnlyList<PlannedShift>> GetAsync(string companyId, DateOnly fromDay, DateOnly toDay)
        {
            // Planned times are wall-clock digits, so the day is read straight from the stored value.
            var (from, _) = LineupTime.WallDayWindow(fromDay);
            var (_, to) = LineupTime.WallDayWindow(toDay);

            var schedules = await _context.Schedules.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.StartDate >= from && s.StartDate < to)
                .Where(s => s.Status.ToLower() == "published" || s.Status.ToLower() == "locked")
                .Select(s => new { s.PersonId, s.StartDate, s.EndDate, s.LocationId }).ToListAsync();
            var shifts = await _context.ScheduleShifts.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.StartDate >= from && s.StartDate < to)
                .Where(s => s.Status.ToLower() == "published" || s.Status.ToLower() == "locked")
                .Select(s => new { s.PersonId, s.StartDate, s.EndDate, s.LocationId }).ToListAsync();
            if (schedules.Count == 0 && shifts.Count == 0) return Array.Empty<PlannedShift>();

            var active = (await _context.Persons.Where(p => p.CompanyId == companyId && p.Status == "Active").Select(p => p.PersonId).ToListAsync()).ToHashSet();
            var companyZone = await _companyZone.GetAsync(companyId);
            var zones = (await _context.Locations.AsNoTracking().Where(l => l.CompanyId == companyId).Select(l => new { l.LocationId, l.TimeZone }).ToListAsync())
                .ToDictionary(l => l.LocationId, l => LineupTime.TryResolve(l.TimeZone, out var found) ? found : companyZone);
            var away = await LoadAwayAsync(companyId, companyZone, from, to);

            return schedules
                .Select(s => (PersonId: int.TryParse(s.PersonId, out var id) ? id : 0, s.StartDate, s.EndDate, s.LocationId))
                .Concat(shifts.Select(s => (s.PersonId, s.StartDate, s.EndDate, LocationId: (int?)s.LocationId)))
                .Where(s => active.Contains(s.PersonId))
                // The web grid saves a night shift with both times on the same date.
                .Select(s => s with { EndDate = s.EndDate <= s.StartDate ? s.EndDate.AddDays(1) : s.EndDate })
                // Longer than a day is the frame around several shifts, not a shift.
                .Where(s => s.EndDate > s.StartDate && s.EndDate - s.StartDate <= TimeSpan.FromDays(1))
                // The same shift can be in both tables.
                .GroupBy(s => (s.PersonId, s.StartDate)).Select(g => g.First())
                .Select(s =>
                {
                    var zone = s.LocationId is { } key && zones.TryGetValue(key, out var found) ? found : companyZone;
                    DateTime Instant(DateTime wall) => LineupTime.WallToInstantUtc(wall, zone);
                    var (expected, end) = ExpectedTime(s.StartDate, s.EndDate, away[s.PersonId]);
                    return new PlannedShift(s.PersonId, DateOnly.FromDateTime(s.StartDate), Instant(s.StartDate), Instant(end), s.LocationId, expected is { } at ? Instant(at) : null);
                })
                .ToList();
        }

        private static (DateTime? Start, DateTime End) ExpectedTime(DateTime start, DateTime end, IEnumerable<TimeOffWindow> away)
        {
            var (from, to) = (start, end);
            foreach (var window in away.OrderBy(w => w.Start))
            {
                if (window.Start <= from && from < window.End) from = window.End;
                else if (window.Start < to && to <= window.End && window.Start > from) to = window.Start;
            }
            return from < to ? (from, to) : (null, end);
        }

        public async Task<ILookup<int, TimeOffWindow>> AwayAsync(string companyId, DateTime from, DateTime to) =>
            await LoadAwayAsync(companyId, await _companyZone.GetAsync(companyId), from, to);

        /// <summary>Approved time off, and the days a manager reported someone sick or off.</summary>
        private async Task<ILookup<int, TimeOffWindow>> LoadAwayAsync(string companyId, TimeZoneInfo zone, DateTime from, DateTime to)
        {
            var approved = await _context.TimeOffRequests.AsNoTracking()
                .Where(t => t.CompanyId == companyId && t.Status == "Approved" && t.StartDate < to.AddDays(2) && t.EndDate > from.AddDays(-2)).ToListAsync();
            var since = from.AddDays(-LeaveLookbackDays);
            var reported = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.EventDate >= since && (e.EventType == "sick" || e.EventType == "timeoff"))
                .Select(e => new { e.PersonId, e.EventDate, e.EventObject }).ToListAsync();

            // An approved request also leaves an event, but only the request knows its hours and whether it was cancelled.
            return approved.SelectMany(t => Windows(t, zone).Select(w => (t.PersonId, Window: w)))
                .Concat(reported.Where(e => e.EventObject?.Contains("timeOffRequestId", StringComparison.OrdinalIgnoreCase) != true).Select(e => (e.PersonId, Window: ReportedDays(e.EventDate, e.EventObject, zone))))
                .ToLookup(a => a.PersonId, a => a.Window);
        }

        // Some hours off on several days are those hours on each day, not everything in between.
        private static IEnumerable<TimeOffWindow> Windows(TimeOffRequest request, TimeZoneInfo zone)
        {
            var whole = TimeOffDecisionService.Window(request, zone);
            if (!request.IsPartialDay || request.PartialStartTime is not { } start || request.PartialEndTime is not { } end || end <= start) return new[] { whole };
            var days = (whole.End.Date - whole.Start.Date).Days;
            return Enumerable.Range(0, days + 1).Select(d => new TimeOffWindow(whole.Start.Date.AddDays(d) + start, whole.Start.Date.AddDays(d) + end));
        }

        /// <summary>The local days a report of sickness or time off covers; the end is excluded.</summary>
        internal static TimeOffWindow ReportedDays(DateTime reportedAt, string? details, TimeZoneInfo zone)
        {
            var (first, last) = (reportedAt, reportedAt);
            try
            {
                using var json = JsonDocument.Parse(details ?? "{}");
                if (json.RootElement.ValueKind == JsonValueKind.Object
                    && json.RootElement.TryGetProperty("start", out var start) && start.ValueKind == JsonValueKind.String && start.TryGetDateTimeOffset(out var from)
                    && json.RootElement.TryGetProperty("end", out var end) && end.ValueKind == JsonValueKind.String && end.TryGetDateTimeOffset(out var to))
                    (first, last) = (from.UtcDateTime, to.UtcDateTime);
            }
            catch (JsonException) { }
            return new TimeOffWindow(TimeOffDecisionService.CalendarDay(first, zone), TimeOffDecisionService.CalendarDay(last, zone).AddDays(1));
        }
    }
}
