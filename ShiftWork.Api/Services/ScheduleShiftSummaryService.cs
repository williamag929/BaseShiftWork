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

        public ScheduleShiftSummaryService(ShiftWorkContext context, IWorkedTimeService workedTime)
        {
            _context = context;
            _workedTime = workedTime;
        }

        /// <summary>One row per person, local day and site. startDate and endDate are local dates, both included.</summary>
        public async Task<List<ScheduleShiftSummaryDto>> GetScheduleShiftSummary(int companyId, DateTime startDate, DateTime endDate, int? locationId, int? personId)
        {
            var company = companyId.ToString();
            var from = DateOnly.FromDateTime(startDate);
            var to = DateOnly.FromDateTime(endDate);

            var shifts = await _workedTime.GetAsync(company, from, to, personId);
            if (shifts.Count == 0) return new List<ScheduleShiftSummaryDto>();

            var people = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == company)
                .Select(p => new { p.PersonId, p.Name })
                .ToDictionaryAsync(p => p.PersonId, p => p.Name);
            var locations = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == company)
                .Select(l => new { l.LocationId, l.Name })
                .ToDictionaryAsync(l => l.LocationId, l => l.Name);
            var areas = await _context.Areas.AsNoTracking()
                .Where(a => a.CompanyId == company)
                .Select(a => new { a.AreaId, a.Name })
                .ToDictionaryAsync(a => a.AreaId, a => a.Name);

            var firstDay = from.ToDateTime(TimeOnly.MinValue);
            var lastDay = to.ToDateTime(TimeOnly.MinValue);
            var approvals = (await _context.ShiftSummaryApprovals.AsNoTracking()
                    .Where(a => a.CompanyId == company && a.Day >= firstDay && a.Day <= lastDay)
                    .ToListAsync())
                .GroupBy(a => (a.PersonId, Day: DateOnly.FromDateTime(a.Day)))
                .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Id).First());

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
                        TotalHours = row.Sum(s => s.Shift.WorkedMinutes) / 60d,
                        ShiftCount = row.Count(),
                        Issue = IssueFor(row.Select(s => s.Shift)),
                        Status = changed ? "shifted" : approval?.Status ?? "shifted",
                        ChangedAfterApproval = changed,
                        ApprovedWithoutHours = !changed && approval is { Status: ShiftSummaryApprovalService.Approved, ApprovedMinutes: null },
                        ApprovedBy = approval?.ApprovedBy,
                        ApprovedAt = approval?.ApprovedAt,
                    };
                })
                .OrderBy(r => r.Day).ThenBy(r => r.PersonName).ThenBy(r => r.LocationName)
                .ToList();
        }

        private static string? IssueFor(IEnumerable<WorkedShift> shifts)
        {
            var list = shifts.ToList();
            if (list.Any(s => s.State == WorkedShiftState.Open)) return "open";
            if (list.Any(s => s.State == WorkedShiftState.MissingClockOut)) return "missing-clock-out";
            if (list.Any(s => s.State == WorkedShiftState.MissingClockIn)) return "missing-clock-in";
            return list.Any(s => s.AutoClockOut) ? "auto-clock-out" : null;
        }
    }
}
