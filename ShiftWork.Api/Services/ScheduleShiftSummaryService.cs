using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public class ScheduleShiftSummaryService : IScheduleShiftSummaryService
    {
        private readonly ShiftWorkContext _context;
        private readonly IWorkedTimeService _workedTime;
        private readonly ICompanySettingsService _settings;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;

        public ScheduleShiftSummaryService(ShiftWorkContext context, IWorkedTimeService workedTime, ICompanySettingsService settings,
            ICompanyTimeZoneService companyZone, TimeProvider time)
        {
            _context = context;
            _workedTime = workedTime;
            _settings = settings;
            _companyZone = companyZone;
            _time = time;
        }

        public async Task<PayPeriodsDto> GetPayPeriodsAsync(string companyId, DateOnly? day = null)
        {
            var settings = await _settings.GetOrCreateSettings(companyId);
            var today = day ?? DateOnly.FromDateTime(
                TimeZoneInfo.ConvertTimeFromUtc(_time.GetUtcNow().UtcDateTime, await _companyZone.GetAsync(companyId)));
            var first = FirstDay(settings.FirstDayOfWeek);

            var current = PayPeriod.Containing(today, settings.PayrollPeriod, first, settings.PayPeriodStart);
            return new PayPeriodsDto(current, current.Previous(settings.PayrollPeriod, first, settings.PayPeriodStart),
                settings.WeeklyOvertimeThreshold, settings.DailyOvertimeThreshold);
        }

        /// <summary>One row per person, local day and site. startDate and endDate are local dates, both included.</summary>
        public async Task<List<ScheduleShiftSummaryDto>> GetScheduleShiftSummary(string companyId, DateTime startDate, DateTime endDate, int? locationId, int? personId)
        {
            var from = DateOnly.FromDateTime(startDate);
            var to = DateOnly.FromDateTime(endDate);

            var settings = await _settings.GetOrCreateSettings(companyId);
            var rule = new OvertimeRule(FirstDay(settings.FirstDayOfWeek),
                Minutes(settings.DailyOvertimeThreshold), Minutes(settings.WeeklyOvertimeThreshold));
            var weekStart = rule.WeekStart(from);

            var week = await _workedTime.GetAsync(companyId, weekStart, to, personId);
            var shifts = week.Where(s => s.Shift.Day >= from).ToList();
            if (shifts.Count == 0) return new List<ScheduleShiftSummaryDto>();

            var people = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId)
                .Select(p => new { p.PersonId, p.Name })
                .ToDictionaryAsync(p => p.PersonId, p => p.Name);
            var locations = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId)
                .Select(l => new { l.LocationId, l.Name })
                .ToDictionaryAsync(l => l.LocationId, l => l.Name);
            var areas = await _context.Areas.AsNoTracking()
                .Where(a => a.CompanyId == companyId)
                .Select(a => new { a.AreaId, a.Name })
                .ToDictionaryAsync(a => a.AreaId, a => a.Name);

            var firstDay = weekStart.ToDateTime(TimeOnly.MinValue);
            var lastDay = to.ToDateTime(TimeOnly.MinValue);
            var approvals = (await _context.ShiftSummaryApprovals.AsNoTracking()
                    .Where(a => a.CompanyId == companyId && a.Day >= firstDay && a.Day <= lastDay)
                    .ToListAsync())
                .GroupBy(a => (a.PersonId, Day: DateOnly.FromDateTime(a.Day)))
                .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Id).First());

            var corrected = (await _context.PunchCorrections.AsNoTracking()
                    .Where(c => c.CompanyId == companyId && c.Day >= from && c.Day <= to)
                    .Select(c => new { c.PersonId, c.Day }).Distinct().ToListAsync())
                .Select(c => (c.PersonId, c.Day)).ToHashSet();

            // A day marked "avoid" is not paid, so it doesn't use up the week either.
            var overtime = OvertimeCalculator.Calculate(
                week.Select(s => s.Shift).Where(s => approvals.GetValueOrDefault((s.PersonId, s.Day))?.Status != "avoid"), rule);

            // An approval covers the whole day, so compare it with every site even when one site is asked for.
            var changedDays = shifts
                .GroupBy(s => (s.Shift.PersonId, s.Shift.Day))
                .Where(day => approvals.TryGetValue(day.Key, out var a)
                    && a.Status == ShiftSummaryApprovalService.Approved
                    && (ShiftSummaryApprovalService.HasUnfinished(day) || !ShiftSummaryApprovalService.Matches(a, day.ToList())))
                .Select(day => day.Key)
                .ToHashSet();

            return shifts
                .Where(s => locationId == null || s.LocationId == locationId)
                .GroupBy(s => (s.Shift.PersonId, s.Shift.Day, s.LocationId))
                .Select(row =>
                {
                    var (person, day, site) = row.Key;
                    approvals.TryGetValue((person, day), out var approval);
                    var changed = changedDays.Contains((person, day));
                    var worked = row.Sum(s => s.Shift.WorkedMinutes);
                    var extra = row.Sum(s => overtime.GetValueOrDefault(s.Shift));
                    var area = row.Select(s => s.AreaId).FirstOrDefault(a => a.HasValue) ?? 0;

                    return new ScheduleShiftSummaryDto
                    {
                        Day = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                        PersonId = person,
                        PersonName = people.GetValueOrDefault(person) ?? $"Person {person}",
                        LocationId = site ?? 0,
                        LocationName = locations.GetValueOrDefault(site ?? 0) ?? "Unknown",
                        AreaId = area,
                        AreaName = areas.GetValueOrDefault(area) ?? "Unknown",
                        MinStartTime = row.Min(s => s.Shift.InUtc),
                        MaxEndTime = row.Max(s => s.Shift.OutUtc),
                        BreakTime = row.Sum(s => s.Shift.BreakMinutes),
                        BreakAutoDeducted = row.Any(s => s.Shift.BreakAutoDeducted),
                        TotalHours = worked / 60d,
                        RegularHours = (worked - extra) / 60d,
                        OvertimeHours = extra / 60d,
                        ShiftCount = row.Count(),
                        Issue = IssueFor(row.Select(s => s.Shift)),
                        Status = changed ? "shifted" : approval?.Status ?? "shifted",
                        ChangedAfterApproval = changed,
                        Corrected = corrected.Contains((person, day)),
                        ApprovedWithoutHours = !changed && approval is { Status: ShiftSummaryApprovalService.Approved, ApprovedMinutes: null },
                        ApprovedBy = approval?.ApprovedBy,
                        ApprovedAt = approval?.ApprovedAt,
                    };
                })
                .OrderBy(r => r.Day).ThenBy(r => r.PersonName).ThenBy(r => r.LocationName)
                .ToList();
        }

        private static DayOfWeek FirstDay(string? name) => name == "Monday" ? DayOfWeek.Monday : DayOfWeek.Sunday;

        private static int Minutes(decimal hours) => (int)Math.Round(hours * 60);

        internal static string? IssueFor(IEnumerable<WorkedShift> shifts)
        {
            var list = shifts.ToList();
            if (list.Any(s => s.State == WorkedShiftState.Open)) return "open";
            if (list.Any(s => s.State == WorkedShiftState.MissingClockOut)) return "missing-clock-out";
            if (list.Any(s => s.State == WorkedShiftState.MissingClockIn)) return "missing-clock-in";
            return list.Any(s => s.AutoClockOut) ? "auto-clock-out" : null;
        }
    }
}
