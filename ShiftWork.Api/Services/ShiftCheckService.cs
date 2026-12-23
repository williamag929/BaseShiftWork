using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IShiftCheckService
    {
        /// <summary>What stands in the way of each shift; the shifts of one call count against each other.</summary>
        Task<ShiftCheckResponse> CheckAsync(string companyId, IReadOnlyList<ShiftDraftDto> shifts);

        /// <summary>Who could take this shift, the best first.</summary>
        Task<IReadOnlyList<ShiftCandidateDto>> CandidatesAsync(string companyId, ShiftDraftDto shift);
    }

    public class ShiftCheckService : IShiftCheckService
    {
        private const int KnowsTheSiteDays = 90;

        private readonly ShiftWorkContext _context;
        private readonly ICompanySettingsService _settings;
        private readonly IScheduleValidationService _validation;
        private readonly IPlannedShiftService _planned;

        public ShiftCheckService(ShiftWorkContext context, ICompanySettingsService settings, IScheduleValidationService validation, IPlannedShiftService planned)
        {
            _context = context;
            _settings = settings;
            _validation = validation;
            _planned = planned;
        }

        private sealed record World(
            CompanySettings Settings, Dictionary<int, Person> People, ILookup<int, Credential> Credentials,
            ILookup<int, Schedule> Saved, ILookup<int, TimeOffWindow> Away);

        public async Task<ShiftCheckResponse> CheckAsync(string companyId, IReadOnlyList<ShiftDraftDto> shifts)
        {
            var drafts = shifts.Select(Wall).ToList();
            var settings = await _settings.GetOrCreateSettings(companyId);
            if (drafts.Count == 0) return new ShiftCheckResponse(settings.NotifyOnShiftAssignment, settings.NotifyOnShiftChanges, settings.AutoApproveShifts, new());

            var world = await LoadAsync(companyId, settings, drafts);
            var checks = new List<ShiftCheckDto>();
            for (var i = 0; i < drafts.Count; i++)
            {
                var draft = drafts[i];
                var others = drafts.Where((d, j) => j != i && d.PersonId == draft.PersonId).ToList();
                checks.Add(new ShiftCheckDto(draft.ScheduleId, draft.PersonId, draft.Start, await ConflictsAsync(companyId, world, draft, others)));
            }
            return new ShiftCheckResponse(settings.NotifyOnShiftAssignment, settings.NotifyOnShiftChanges, settings.AutoApproveShifts, checks);
        }

        public async Task<IReadOnlyList<ShiftCandidateDto>> CandidatesAsync(string companyId, ShiftDraftDto shift)
        {
            var draft = Wall(shift);
            var settings = await _settings.GetOrCreateSettings(companyId);
            var world = await LoadAsync(companyId, settings, new[] { draft }, everybody: true);
            var since = draft.Start.AddDays(-KnowsTheSiteDays);
            var known = (await _context.Schedules.AsNoTracking()
                    .Where(s => s.CompanyId == companyId && s.LocationId == draft.LocationId && s.Status != "void" && s.StartDate >= since && s.StartDate < draft.Start)
                    .Select(s => s.PersonId).Distinct().ToListAsync())
                .ToHashSet();
            var (weekStart, weekEnd) = Week(settings, draft.Start);

            var found = new List<ShiftCandidateDto>();
            foreach (var person in world.People.Values.Where(p => p.PersonId != draft.PersonId && IsActive(p)))
            {
                if (world.Away[person.PersonId].Any(w => w.Overlaps(draft.Start, draft.End))) continue;
                var conflicts = await ConflictsAsync(companyId, world, draft with { PersonId = person.PersonId }, Array.Empty<ShiftDraftDto>());
                if (conflicts.Any(c => c.Blocking)) continue;
                var hours = world.Saved[person.PersonId].Where(s => s.StartDate >= weekStart && s.StartDate < weekEnd).Sum(s => Hours(s.StartDate, s.EndDate));
                found.Add(new ShiftCandidateDto(person.PersonId, person.Name, hours, known.Contains(person.PersonId.ToString()), conflicts));
            }

            return found.OrderBy(c => c.Conflicts.Count > 0).ThenByDescending(c => c.WorkedHere).ThenBy(c => c.WeekHours).ThenBy(c => c.Name).ToList();
        }

        private async Task<World> LoadAsync(string companyId, CompanySettings settings, IReadOnlyList<ShiftDraftDto> drafts, bool everybody = false)
        {
            var ids = drafts.Select(d => d.PersonId).Distinct().ToList();
            var people = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && (everybody || ids.Contains(p.PersonId))).ToDictionaryAsync(p => p.PersonId);
            var credentials = (await _context.Credentials.AsNoTracking()
                    .Where(c => c.CompanyId == companyId && c.Status == "Active" && (everybody || ids.Contains(c.PersonId))).ToListAsync())
                .ToLookup(c => c.PersonId);

            var from = Week(settings, drafts.Min(d => d.Start)).Start;
            var to = Week(settings, drafts.Max(d => d.Start)).End;
            // A shift being changed is counted as it would be, not also as it is saved.
            var changing = drafts.Where(d => d.ScheduleId.HasValue).Select(d => d.ScheduleId!.Value).ToList();
            var before = from.AddDays(-1);
            var saved = (await _context.Schedules.AsNoTracking()
                    .Where(s => s.CompanyId == companyId && s.Status != "void" && s.StartDate >= before && s.StartDate < to && !changing.Contains(s.ScheduleId))
                    .ToListAsync())
                .Where(s => int.TryParse(s.PersonId, out _))
                .ToLookup(s => int.Parse(s.PersonId));

            return new World(settings, people, credentials, saved, await _planned.AwayAsync(companyId, from, to));
        }

        private async Task<List<ShiftConflictDto>> ConflictsAsync(string companyId, World world, ShiftDraftDto draft, IReadOnlyList<ShiftDraftDto> others)
        {
            var found = new List<ShiftConflictDto>();
            if (!world.People.TryGetValue(draft.PersonId, out var person))
            {
                found.Add(new ShiftConflictDto("unknown_person", true));
                return found;
            }

            var settings = world.Settings;
            var saved = world.Saved[draft.PersonId].ToList();
            if (!settings.AllowOverlappingShifts
                && (saved.Any(s => s.StartDate < draft.End && s.EndDate > draft.Start) || others.Any(o => o.Start < draft.End && o.End > draft.Start)))
                found.Add(new ShiftConflictDto("overlap", true));

            var rules = await _validation.ValidateSchedule(companyId, new Schedule
            {
                CompanyId = companyId, PersonId = draft.PersonId.ToString(), LocationId = draft.LocationId, StartDate = draft.Start, EndDate = draft.End,
            }, draft.PersonId, draft.ScheduleId);
            // The same rules a save applies, by name, so the phone can say them in its language.
            if (rules.Errors.Any(e => e.Contains("hours between shifts"))) found.Add(new ShiftConflictDto("rest", true, Limit: settings.MinimumHoursBetweenShifts));
            if (rules.Errors.Any(e => e.Contains("daily hours"))) found.Add(new ShiftConflictDto("daily_max", true, Limit: settings.MaximumDailyHours));

            if (world.Away[draft.PersonId].Any(w => w.Overlaps(draft.Start, draft.End))) found.Add(new ShiftConflictDto("away", false, Date: draft.Start.Date));
            var expired = world.Credentials[draft.PersonId].Where(c => c.ExpiryDate.Date < draft.Start.Date).OrderBy(c => c.ExpiryDate).FirstOrDefault();
            if (expired != null) found.Add(new ShiftConflictDto("credential", false, Name: expired.Name, Date: expired.ExpiryDate.Date));
            if (!IsActive(person)) found.Add(new ShiftConflictDto("inactive", false));

            var (weekStart, weekEnd) = Week(settings, draft.Start);
            var hours = saved.Where(s => s.StartDate >= weekStart && s.StartDate < weekEnd).Sum(s => Hours(s.StartDate, s.EndDate))
                + others.Where(o => o.Start >= weekStart && o.Start < weekEnd).Sum(o => Hours(o.Start, o.End))
                + Hours(draft.Start, draft.End);
            if (settings.MaximumWeeklyHours is { } maximum && hours > maximum)
                found.Add(new ShiftConflictDto("weekly_max", false, hours, maximum));
            else if (settings.WeeklyOvertimeThreshold > 0 && hours > settings.WeeklyOvertimeThreshold)
                found.Add(new ShiftConflictDto("overtime", false, hours, settings.WeeklyOvertimeThreshold));

            if (rules.Warnings.Any(e => e.Contains("consecutive"))) found.Add(new ShiftConflictDto("consecutive", false, Limit: settings.MaximumConsecutiveWorkDays));
            return found;
        }

        private static bool IsActive(Person person) => string.Equals(person.Status, "Active", StringComparison.OrdinalIgnoreCase);

        /// <summary>Shift times are wall-clock digits stored as UTC; a night may be sent with both times on one day.</summary>
        private static ShiftDraftDto Wall(ShiftDraftDto draft)
        {
            var start = DateTime.SpecifyKind(draft.Start, DateTimeKind.Utc);
            var end = DateTime.SpecifyKind(draft.End, DateTimeKind.Utc);
            return draft with { Start = start, End = end <= start ? end.AddDays(1) : end };
        }

        private static decimal Hours(DateTime start, DateTime end) =>
            Math.Round((decimal)((end <= start ? end.AddDays(1) : end) - start).TotalMinutes / 60m, 2);

        private static (DateTime Start, DateTime End) Week(CompanySettings settings, DateTime day)
        {
            var first = string.Equals(settings.FirstDayOfWeek, "Monday", StringComparison.OrdinalIgnoreCase) ? DayOfWeek.Monday : DayOfWeek.Sunday;
            var start = day.Date.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7));
            return (start, start.AddDays(7));
        }
    }
}
