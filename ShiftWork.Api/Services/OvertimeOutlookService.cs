using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Services
{
    public interface IOvertimeOutlookService
    {
        /// <summary>Who is past the company's limit this week, or will be if the planned shifts are worked.</summary>
        Task<OvertimeOutlookDto> GetAsync(string companyId);
    }

    public class OvertimeOutlookService : IOvertimeOutlookService
    {
        private readonly ShiftWorkContext _context;
        private readonly IWorkedTimeService _workedTime;
        private readonly IPlannedShiftService _planned;
        private readonly ICompanySettingsService _settings;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;

        public OvertimeOutlookService(ShiftWorkContext context, IWorkedTimeService workedTime, IPlannedShiftService planned,
            ICompanySettingsService settings, ICompanyTimeZoneService companyZone, TimeProvider time)
        {
            _context = context;
            _workedTime = workedTime;
            _planned = planned;
            _settings = settings;
            _companyZone = companyZone;
            _time = time;
        }

        public async Task<OvertimeOutlookDto> GetAsync(string companyId)
        {
            var settings = await _settings.GetOrCreateSettings(companyId);
            var rule = OvertimeRule.For(settings);
            var now = _time.GetUtcNow().UtcDateTime;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, await _companyZone.GetAsync(companyId)));
            var from = rule.WeekStart(today);
            var to = from.AddDays(6);

            // A day marked "avoid" is not paid, so it doesn't use up the week.
            var firstDay = from.ToDateTime(TimeOnly.MinValue);
            var lastDay = to.ToDateTime(TimeOnly.MinValue);
            var unpaid = (await _context.ShiftSummaryApprovals.AsNoTracking()
                    .Where(a => a.CompanyId == companyId && a.Day >= firstDay && a.Day <= lastDay)
                    .Select(a => new { a.Id, a.PersonId, a.Day, a.Status }).ToListAsync())
                .GroupBy(a => (a.PersonId, Day: DateOnly.FromDateTime(a.Day)))
                .Where(g => g.OrderByDescending(a => a.Id).First().Status == "avoid")
                .Select(g => g.Key).ToHashSet();
            var worked = (await _workedTime.GetAsync(companyId, from, to)).Select(s => s.Shift).Where(s => !unpaid.Contains((s.PersonId, s.Day))).ToList();
            var planned = await _planned.GetAsync(companyId, from, to);

            WorkedShift Until(WorkedShift shift, DateTime end)
            {
                var minutes = (int)Math.Round((end - shift.InUtc!.Value).TotalMinutes, MidpointRounding.AwayFromZero);
                return shift with { OutUtc = end, WorkedMinutes = Math.Max(0, minutes), BreakFromRule = true, State = WorkedShiftState.Complete };
            }
            var breakRule = await BreakRules.ForAsync(_context, companyId, settings.AutoDeductBreakMinutes);
            List<WorkedShift> WithBreaks(IEnumerable<WorkedShift> shifts) => WorkedTimeCalculator.ApplyBreakRule(shifts, breakRule).ToList();

            var open = worked.Where(s => s.State == WorkedShiftState.Open).ToList();
            var done = worked.Where(s => s.State != WorkedShiftState.Open).ToList();
            var soFar = WithBreaks(done.Concat(open.Select(s => Until(s, now))));
            var expected = WithBreaks(done
                .Concat(open.Select(s => Until(s, planned
                    .Where(p => p.PersonId == s.PersonId && p.StartUtc <= now && p.EndUtc > now).Select(p => p.EndUtc).Append(now).Max())))
                // Someone who hasn't arrived yet, or is out for a while, can still work what is left of the shift.
                .Concat(planned.Where(p => p.ExpectedUtc > now || (p.ExpectedUtc != null && p.EndUtc > now && !open.Any(s => s.PersonId == p.PersonId))).Select(p => Until(
                    new WorkedShift(p.PersonId, p.Day, p.ExpectedUtc > now ? p.ExpectedUtc : now, null, p.LocationId, 0, 0, false, false, false, WorkedShiftState.Open), p.EndUtc))));

            var overtimeNow = OvertimeByPerson(soFar, rule);
            var overtimeExpected = OvertimeByPerson(expected, rule);
            var minutesNow = soFar.ToLookup(s => s.PersonId, s => s.WorkedMinutes);
            var minutesExpected = expected.ToLookup(s => s.PersonId, s => s.WorkedMinutes);
            var ids = overtimeExpected.Keys.ToList();
            var names = await _context.Persons.AsNoTracking().Where(p => p.CompanyId == companyId && ids.Contains(p.PersonId))
                .Select(p => new { p.PersonId, p.Name }).ToDictionaryAsync(p => p.PersonId, p => p.Name);

            var people = ids.Where(names.ContainsKey)
                .Select(id => new OvertimeOutlookPersonDto(id, names[id], minutesNow[id].Sum() / 60d,
                    (minutesExpected[id].Sum() - minutesNow[id].Sum()) / 60d, overtimeNow.GetValueOrDefault(id) / 60d, overtimeExpected[id] / 60d))
                .OrderByDescending(p => p.ExpectedOvertimeHours).ThenBy(p => p.Name).ToList();
            return new OvertimeOutlookDto(from, to, settings.WeeklyOvertimeThreshold, settings.DailyOvertimeThreshold, people);
        }

        private static Dictionary<int, int> OvertimeByPerson(IEnumerable<WorkedShift> shifts, OvertimeRule rule) =>
            OvertimeCalculator.Calculate(shifts, rule).GroupBy(s => s.Key.PersonId)
                .Select(g => (g.Key, Minutes: g.Sum(s => s.Value))).Where(p => p.Minutes > 0).ToDictionary(p => p.Key, p => p.Minutes);
    }
}
