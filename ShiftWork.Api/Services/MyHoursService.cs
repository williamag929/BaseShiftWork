using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Services
{
    public interface IMyHoursService
    {
        Task<MyHoursDto> GetAsync(string companyId, int personId);
    }

    /// <summary>One person's hours of this week and of the last two pay periods, from the same summary the company reads.</summary>
    public class MyHoursService : IMyHoursService
    {
        private readonly ShiftWorkContext _context;
        private readonly IScheduleShiftSummaryService _summaries;
        private readonly ICompanySettingsService _settings;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;

        public MyHoursService(ShiftWorkContext context, IScheduleShiftSummaryService summaries, ICompanySettingsService settings,
            ICompanyTimeZoneService companyZone, TimeProvider time)
        {
            _context = context;
            _summaries = summaries;
            _settings = settings;
            _companyZone = companyZone;
            _time = time;
        }

        public async Task<MyHoursDto> GetAsync(string companyId, int personId)
        {
            var zone = await _companyZone.GetAsync(companyId);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_time.GetUtcNow().UtcDateTime, zone));
            var rule = OvertimeRule.For(await _settings.GetOrCreateSettings(companyId));
            var weekStart = rule.WeekStart(today);
            var periods = await _summaries.GetPayPeriodsAsync(companyId, today);

            async Task<MyPeriodDto> Period(DateOnly start, DateOnly end)
            {
                var rows = await _summaries.GetScheduleShiftSummary(companyId,
                    start.ToDateTime(TimeOnly.MinValue), end.ToDateTime(TimeOnly.MinValue), null, personId);
                return Of(start, end, rows);
            }

            var number = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && p.PersonId == personId)
                .Select(p => p.EmployeeNumber)
                .FirstOrDefaultAsync();

            return new MyHoursDto(number,
                await Period(weekStart, weekStart.AddDays(6)),
                await Period(periods.Current.Start, periods.Current.End),
                await Period(periods.Previous.Start, periods.Previous.End));
        }

        private static MyPeriodDto Of(DateOnly start, DateOnly end, List<ScheduleShiftSummaryDto> rows)
        {
            var days = rows.GroupBy(r => DateOnly.FromDateTime(r.Day)).OrderBy(g => g.Key).Select(g =>
            {
                var issue = new[] { "open", "missing-clock-out", "missing-clock-in", "auto-clock-out" }
                    .FirstOrDefault(i => g.Any(r => r.Issue == i));
                var status = g.First().Status == "avoid" ? "not_paid"
                    : issue == "open" ? "working"
                    : issue is "missing-clock-out" or "missing-clock-in" ? "fix"
                    : g.First().Status == ShiftSummaryApprovalService.Approved ? "approved"
                    : "waiting";
                return (Day: g.Key, Status: status, Issue: issue == "open" ? null : issue,
                    Regular: Minutes(g.Sum(r => r.RegularHours)), Overtime: Minutes(g.Sum(r => r.OvertimeHours)),
                    Break: (int)Math.Round(g.Sum(r => r.BreakTime)), Auto: g.Any(r => r.BreakAutoDeducted));
            }).ToList();

            // Regular and overtime are rounded apart, as in the payroll file.
            var paid = days.Where(d => d.Status != "not_paid").ToList();
            var regular = HoursRounding.Split(paid.Select(d => d.Regular).ToList());
            var overtime = HoursRounding.Split(paid.Select(d => d.Overtime).ToList());
            var rounded = paid.Select((d, i) => (d.Day, Regular: regular[i], Overtime: overtime[i])).ToDictionary(d => d.Day);

            var shown = days.Select(d =>
            {
                var (extra, normal) = rounded.TryGetValue(d.Day, out var r)
                    ? (r.Overtime, r.Regular)
                    : (HoursRounding.Of(d.Overtime), HoursRounding.Of(d.Regular));
                return new MyDayDto(d.Day, d.Status, normal + extra, normal, extra, d.Break, d.Auto, d.Issue);
            }).ToList();

            var approved = paid.Where(d => d.Status == "approved").ToList();
            var total = regular.Sum() + overtime.Sum();
            var yes = HoursRounding.Of(approved.Sum(d => d.Regular)) + HoursRounding.Of(approved.Sum(d => d.Overtime));
            return new MyPeriodDto(start, end, total, yes, total - yes, regular.Sum(), overtime.Sum(), shown);
        }

        private static int Minutes(double hours) => (int)Math.Round(hours * 60);
    }
}
