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
        private const int MostCandidates = 20;

        private readonly ShiftWorkContext _context;
        private readonly ICompanySettingsService _settings;
        private readonly IPlannedShiftService _planned;

        public ShiftCheckService(ShiftWorkContext context, ICompanySettingsService settings, IPlannedShiftService planned)
        {
            _context = context;
            _settings = settings;
            _planned = planned;
        }

        private sealed record World(
            CompanySettings Settings, Dictionary<int, Person> People, ILookup<int, Credential> Credentials,
            ILookup<int, WorkSpan> Saved, ILookup<int, TimeOffWindow> Away);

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
                checks.Add(new ShiftCheckDto(draft.ScheduleId, draft.PersonId, draft.Start, Conflicts(world, draft, others)));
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
            var (weekStart, weekEnd) = ShiftRules.Week(settings, draft.Start);

            var found = new List<ShiftCandidateDto>();
            foreach (var person in world.People.Values.Where(p => p.PersonId != draft.PersonId && IsActive(p)))
            {
                if (world.Away[person.PersonId].Any(w => w.Overlaps(draft.Start, draft.End))) continue;
                var conflicts = Conflicts(world, draft with { PersonId = person.PersonId }, Array.Empty<ShiftDraftDto>());
                if (conflicts.Any(c => c.Blocking)) continue;
                var hours = Math.Round(world.Saved[person.PersonId].Where(s => s.Start >= weekStart && s.Start < weekEnd).Sum(s => s.Hours), 2);
                found.Add(new ShiftCandidateDto(person.PersonId, person.Name, hours, known.Contains(person.PersonId.ToString()), conflicts));
            }

            return found.OrderBy(c => c.Conflicts.Any(x => x.Code == "overlap")).ThenBy(c => c.Conflicts.Count > 0)
                .ThenByDescending(c => c.WorkedHere).ThenBy(c => c.WeekHours).ThenBy(c => c.Name)
                .Take(MostCandidates).ToList();
        }

        private async Task<World> LoadAsync(string companyId, CompanySettings settings, IReadOnlyList<ShiftDraftDto> drafts, bool everybody = false)
        {
            var ids = drafts.Select(d => d.PersonId).Distinct().ToList();
            var people = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && (everybody || ids.Contains(p.PersonId))).ToDictionaryAsync(p => p.PersonId);
            var credentials = (await _context.Credentials.AsNoTracking()
                    .Where(c => c.CompanyId == companyId && c.Status == "Active" && (everybody || ids.Contains(c.PersonId))).ToListAsync())
                .ToLookup(c => c.PersonId);

            var (from, to) = ShiftRules.Around(settings, drafts.Min(d => d.Start), drafts.Max(d => d.End));
            // A shift being changed is counted as it would be, not also as it is saved.
            var changing = drafts.Where(d => d.ScheduleId.HasValue).Select(d => d.ScheduleId!.Value).ToList();
            var schedules = await _context.Schedules.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.Status != "void" && s.StartDate >= from && s.StartDate < to && !changing.Contains(s.ScheduleId))
                .Select(s => new { s.PersonId, s.StartDate, s.EndDate }).ToListAsync();
            var parts = await _context.ScheduleShifts.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.StartDate >= from && s.StartDate < to && !changing.Contains(s.ScheduleId))
                .Where(s => s.Status.ToLower() == "published" || s.Status.ToLower() == "locked")
                .Select(s => new { s.PersonId, s.StartDate, s.EndDate }).ToListAsync();

            var saved = schedules
                .Select(s => (PersonId: int.TryParse(s.PersonId, out var id) ? id : 0, Span: WorkSpan.Of(s.StartDate, s.EndDate)))
                .Concat(parts.Select(s => (s.PersonId, Span: WorkSpan.Of(s.StartDate, s.EndDate)))
                    // Longer than a day is the frame around several shifts, not a shift.
                    .Where(s => s.Span.End - s.Span.Start <= TimeSpan.FromDays(1)))
                // The same shift can be in both tables.
                .GroupBy(s => (s.PersonId, s.Span.Start)).Select(g => g.First())
                .ToLookup(s => s.PersonId, s => s.Span);

            return new World(settings, people, credentials, saved, await _planned.AwayAsync(companyId, from, to));
        }

        private static List<ShiftConflictDto> Conflicts(World world, ShiftDraftDto draft, IReadOnlyList<ShiftDraftDto> others)
        {
            var found = new List<ShiftConflictDto>();
            if (!world.People.TryGetValue(draft.PersonId, out var person))
            {
                found.Add(new ShiftConflictDto("unknown_person", true));
                return found;
            }

            var settings = world.Settings;
            var work = world.Saved[draft.PersonId].Concat(others.Select(o => new WorkSpan(o.Start, o.End))).ToList();
            var breaks = ShiftRules.Evaluate(settings, new WorkSpan(draft.Start, draft.End), work);
            // Said even where the company allows it, so nobody already working is taken for free.
            if (breaks.Overlap) found.Add(new ShiftConflictDto("overlap", !settings.AllowOverlappingShifts));
            if (breaks.Rest) found.Add(new ShiftConflictDto("rest", true, Limit: settings.MinimumHoursBetweenShifts));
            if (breaks.DailyMax) found.Add(new ShiftConflictDto("daily_max", true, Limit: settings.MaximumDailyHours));

            if (world.Away[draft.PersonId].Any(w => w.Overlaps(draft.Start, draft.End))) found.Add(new ShiftConflictDto("away", false, Date: draft.Start.Date));
            var expired = world.Credentials[draft.PersonId].Where(c => c.ExpiryDate.Date < draft.Start.Date).OrderBy(c => c.ExpiryDate).FirstOrDefault();
            if (expired != null) found.Add(new ShiftConflictDto("credential", false, Name: expired.Name, Date: expired.ExpiryDate.Date));
            if (!IsActive(person)) found.Add(new ShiftConflictDto("inactive", false));

            var hours = breaks.WeekHours;
            if (settings.MaximumWeeklyHours is { } maximum && hours > maximum)
                found.Add(new ShiftConflictDto("weekly_max", false, hours, maximum));
            else if (settings.WeeklyOvertimeThreshold > 0 && hours > settings.WeeklyOvertimeThreshold)
                found.Add(new ShiftConflictDto("overtime", false, hours, settings.WeeklyOvertimeThreshold));

            if (breaks.Consecutive) found.Add(new ShiftConflictDto("consecutive", false, Limit: settings.MaximumConsecutiveWorkDays));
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
    }
}
