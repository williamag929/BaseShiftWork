using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public enum PayrollShape { Day, Totals }

    /// <param name="From">First local day, included.</param>
    /// <param name="To">Last local day, included.</param>
    /// <param name="SeesTimeOff">Whether the reader may see other people's time off.</param>
    public record PayrollQuery(DateOnly From, DateOnly To, PayrollShape Shape, int? LocationId, SiteScope Scope, bool SeesTimeOff, int? OwnPersonId);

    public interface IPayrollExportService
    {
        Task<PayrollExportDto> BuildAsync(string companyId, PayrollQuery query);
    }

    /// <summary>The hours that go to another system to be paid. It counts hours only: no rates and no money.</summary>
    public class PayrollExportService : IPayrollExportService
    {
        /// <summary>A quarter: longer than any pay period.</summary>
        public const int MaxDays = 93;

        private readonly ShiftWorkContext _context;
        private readonly IWorkedTimeService _workedTime;
        private readonly ICompanySettingsService _settings;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;

        public PayrollExportService(ShiftWorkContext context, IWorkedTimeService workedTime, ICompanySettingsService settings,
            ICompanyTimeZoneService companyZone, TimeProvider time)
        {
            _context = context;
            _workedTime = workedTime;
            _settings = settings;
            _companyZone = companyZone;
            _time = time;
        }

        private sealed record Named(string Name, string Number, bool Sample);

        /// <summary>Minutes of one person, day, site and cost code, or of one day of time off.</summary>
        private sealed record Piece(int PersonId, DateOnly Day, string Site, string CostCode, string CostCodeName,
            string TimeOffType, string ApprovedBy, int Regular, int Overtime, int TimeOff);

        public async Task<PayrollExportDto> BuildAsync(string companyId, PayrollQuery query)
        {
            var (from, to) = (query.From, query.To);
            if (to < from) throw new ArgumentException("The last day is before the first day.");
            if (to.DayNumber - from.DayNumber >= MaxDays) throw new ArgumentException($"Ask for {MaxDays} days or fewer.");

            var zone = await _companyZone.GetAsync(companyId);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_time.GetUtcNow().UtcDateTime, zone));
            var paidTypes = PaidTimeOff.Of((await _settings.GetOrCreateSettings(companyId)).PaidTimeOffTypes);
            var file = new PayrollExportDto
            {
                PaidTimeOffTypes = paidTypes,
                From = from, To = to, Shape = query.Shape == PayrollShape.Day ? "day" : "totals",
                Partial = query.LocationId != null || query.Scope.Limited, PeriodNotOver = to >= today,
            };

            var people = (await _context.Persons.AsNoTracking()
                    .Where(p => p.CompanyId == companyId)
                    .Select(p => new { p.PersonId, p.Name, p.EmployeeNumber, p.IsSandbox })
                    .ToListAsync())
                .ToDictionary(p => p.PersonId, p => new Named(p.Name, p.EmployeeNumber ?? "", p.IsSandbox));
            Named Who(int id) => people.GetValueOrDefault(id) ?? new Named($"Person {id}", "", false);

            var members = (await _context.CompanyUsers.AsNoTracking()
                    .Where(u => u.CompanyId == companyId)
                    .Select(u => new { u.CompanyUserId, u.DisplayName, u.Email })
                    .ToListAsync())
                .ToDictionary(u => u.CompanyUserId, u => string.IsNullOrWhiteSpace(u.DisplayName) ? u.Email : u.DisplayName);
            string Approver(int? person, string? member) =>
                person is { } id && people.TryGetValue(id, out var found) ? found.Name
                : member != null ? members.GetValueOrDefault(member) ?? "" : "";

            var pieces = new List<Piece>();
            var sample = new HashSet<int>();
            var worked = await AddWorkedAsync(companyId, query, file, pieces, sample, Who, Approver);
            await AddTimeOffAsync(companyId, query, zone, file, pieces, worked, sample, Who, Approver);
            file.SamplePeopleLeftOut = sample.Count;

            Fill(file, pieces, Who, query.Shape);
            file.Fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(file)));
            return file;
        }

        /// <returns>The person and day of the work in the period, approved or not.</returns>
        private async Task<HashSet<(int PersonId, DateOnly Day)>> AddWorkedAsync(string companyId, PayrollQuery query, PayrollExportDto file, List<Piece> pieces,
            HashSet<int> sample, Func<int, Named> who, Func<int?, string?, string> approver)
        {
            var (from, to) = (query.From, query.To);
            var rule = OvertimeRule.For(await _settings.GetOrCreateSettings(companyId));
            var weekStart = rule.WeekStart(from);
            var week = await _workedTime.GetAsync(companyId, weekStart, to);

            var firstDay = weekStart.ToDateTime(TimeOnly.MinValue);
            var lastDay = to.ToDateTime(TimeOnly.MinValue);
            var approvals = (await _context.ShiftSummaryApprovals.AsNoTracking()
                    .Where(a => a.CompanyId == companyId && a.Day >= firstDay && a.Day <= lastDay)
                    .ToListAsync())
                .GroupBy(a => (a.PersonId, Day: DateOnly.FromDateTime(a.Day)))
                .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Id).First());

            // The same hours use up the week here as on the hours screen.
            var overtime = OvertimeCalculator.Calculate(
                week.Select(s => s.Shift).Where(s => approvals.GetValueOrDefault((s.PersonId, s.Day))?.Status != "avoid"), rule);

            var sites = await _context.Locations.AsNoTracking().Where(l => l.CompanyId == companyId)
                .ToDictionaryAsync(l => l.LocationId, l => l.Name);
            var codes = await (
                    from area in _context.Areas.AsNoTracking()
                    join code in _context.CostCodes.AsNoTracking() on area.CostCodeId equals (int?)code.CostCodeId
                    where area.CompanyId == companyId && code.CompanyId == companyId
                    select new { area.AreaId, code.Code, code.Name })
                .ToDictionaryAsync(c => c.AreaId, c => (c.Code, c.Name));

            bool Visible(int person, int? site) => query.Scope.IsOwn(person)
                || (query.Scope.SeesPerson(person) && (site == null || query.Scope.Sees(site)));
            bool Asked(IEnumerable<AttributedShift> day, int person) =>
                day.Any(s => Visible(person, s.LocationId) && (query.LocationId == null || s.LocationId == query.LocationId));

            var days = week.GroupBy(s => (s.Shift.PersonId, s.Shift.Day)).ToDictionary(g => g.Key, g => g.ToList());
            // Approved hours whose punches are all gone have changed too.
            foreach (var (key, approval) in approvals)
                if (approval.Status == ShiftSummaryApprovalService.Approved && approval.ApprovedMinutes > 0 && !days.ContainsKey(key))
                    days[key] = new List<AttributedShift>();

            // Day and reason of what is left out, and the days whose hours are in the file.
            var missing = new List<(int PersonId, DateOnly Day)>();
            var paid = new List<(int PersonId, DateOnly Day)>();
            var worked = new HashSet<(int PersonId, DateOnly Day)>();
            var autoBreakMinutes = 0;

            foreach (var (key, shifts) in days.OrderBy(d => d.Key.Day).ThenBy(d => d.Key.PersonId))
            {
                var (person, day) = key;
                var approval = approvals.GetValueOrDefault(key);
                var gone = shifts.Count == 0;
                var shown = gone ? query.LocationId == null && Visible(person, null) : Asked(shifts, person);
                var inPeriod = day >= from;
                if (who(person).Sample)
                {
                    if (shown && inPeriod) sample.Add(person);
                    continue;
                }

                if (approval?.Status == "avoid")
                {
                    if (!shown || !inPeriod) continue;
                    file.AvoidedDays++;
                    file.AvoidedHours += HoursRounding.Of(shifts.Where(s => Visible(person, s.LocationId)
                        && (query.LocationId == null || s.LocationId == query.LocationId)).Sum(s => s.Shift.WorkedMinutes));
                    continue;
                }

                if (shown && inPeriod && !gone) worked.Add(key);

                var reason = ScheduleShiftSummaryService.IssueFor(shifts.Select(s => s.Shift)) is { } issue && issue != "auto-clock-out" ? issue
                    : approval?.Status != ShiftSummaryApprovalService.Approved ? "waiting"
                    : gone || !ShiftSummaryApprovalService.Matches(approval, shifts) ? "changed"
                    : null;

                if (reason != null)
                {
                    missing.Add(key);
                    if (shown && inPeriod) file.LeftOut.Add(new PayrollLeftOutDto(person, who(person).Name, day, reason));
                    continue;
                }
                if (!inPeriod) continue;
                if (!shown) continue;
                paid.Add(key);
                if (approval!.ApprovedMinutes == null) file.ApprovedWithoutHours++;

                var mine = shifts
                    .Where(s => Visible(person, s.LocationId) && (query.LocationId == null || s.LocationId == query.LocationId))
                    .ToList();
                var deducted = mine.Where(s => s.Shift.BreakAutoDeducted).ToList();
                file.AutoBreakShifts += deducted.Count;
                autoBreakMinutes += deducted.Sum(s => s.Shift.BreakMinutes);
                // Approved, and still nothing to pay: said, so that nobody is missing without a word.
                if (mine.Sum(s => s.Shift.WorkedMinutes) == 0)
                {
                    file.LeftOut.Add(new PayrollLeftOutDto(person, who(person).Name, day, deducted.Count > 0 ? "break-took-all" : "no-hours"));
                    continue;
                }

                var by = approver(approval.ApprovedBy, approval.ApprovedByCompanyUserId);
                var rows = mine
                    .GroupBy(s => (s.LocationId, Code: s.AreaId is { } area && codes.TryGetValue(area, out var code) ? code : ("", "")));
                foreach (var row in rows)
                {
                    var minutes = row.Sum(s => s.Shift.WorkedMinutes);
                    var extra = row.Sum(s => overtime.GetValueOrDefault(s.Shift));
                    if (minutes == 0) continue;
                    pieces.Add(new Piece(person, day, row.Key.LocationId is { } site ? sites.GetValueOrDefault(site) ?? "" : "",
                        row.Key.Code.Item1, row.Key.Code.Item2, "", by, minutes - extra, extra, 0));
                }
            }

            // Hours are used up in the order worked: a day still to be settled can move the overtime of the days after it.
            file.OvertimeMayChange = rule.WeeklyMinutes > 0 && missing.Any(m => paid.Any(p =>
                p.PersonId == m.PersonId && p.Day > m.Day && rule.WeekStart(p.Day) == rule.WeekStart(m.Day)));
            file.AutoBreakHours = HoursRounding.Of(autoBreakMinutes);
            return worked;
        }

        private async Task AddTimeOffAsync(string companyId, PayrollQuery query, TimeZoneInfo zone, PayrollExportDto file, List<Piece> pieces,
            HashSet<(int PersonId, DateOnly Day)> worked, HashSet<int> sample, Func<int, Named> who, Func<int?, string?, string> approver)
        {
            // Time off has no site, so a file of one site would repeat it in each.
            if (query.LocationId != null) return;
            file.TimeOffHidden = !query.SeesTimeOff;

            var (from, to) = (query.From, query.To);
            // A day of margin: phone requests are stored as instants.
            var start = from.AddDays(-1).ToDateTime(TimeOnly.MinValue);
            var end = to.AddDays(2).ToDateTime(TimeOnly.MinValue);
            var requests = await _context.TimeOffRequests.AsNoTracking()
                .Where(t => t.CompanyId == companyId && t.Status == "Approved" && t.StartDate < end && t.EndDate >= start)
                .OrderBy(t => t.StartDate).ThenBy(t => t.TimeOffRequestId)
                .ToListAsync();

            var both = new HashSet<(int, DateOnly)>();

            foreach (var request in requests)
            {
                var person = request.PersonId;
                if (!query.SeesTimeOff && person != query.OwnPersonId) continue;
                if (!query.Scope.IsOwn(person) && !query.Scope.SeesPerson(person)) continue;

                var first = TimeOffDecisionService.CalendarDay(request.StartDate, zone);
                var last = TimeOffDecisionService.CalendarDay(request.EndDate, zone);
                var (firstDay, lastDay) = (DateOnly.FromDateTime(first), DateOnly.FromDateTime(last));
                if (lastDay < from || firstDay > to || lastDay < firstDay) continue;
                if (who(person).Sample)
                {
                    sample.Add(person);
                    continue;
                }

                void LeaveOut(string reason) => file.TimeOffNotIncluded.Add(
                    new PayrollTimeOffDto(person, who(person).Name, firstDay, lastDay, request.Type, reason));

                // What goes in is the company's setting. Balances are another matter and are not touched.
                if (!file.PaidTimeOffTypes.Contains(request.Type, StringComparer.OrdinalIgnoreCase))
                {
                    LeaveOut(string.Equals(request.Type, "Unpaid", StringComparison.OrdinalIgnoreCase) ? "unpaid" : "not-paid-setting");
                    continue;
                }

                var hours = HoursByDay(request, first, last, from, to);
                if (hours == null)
                {
                    LeaveOut("hours-unknown");
                    continue;
                }
                var by = approver(request.ApprovedBy, request.ApprovedByCompanyUserId);
                foreach (var (day, minutes) in hours)
                {
                    pieces.Add(new Piece(person, day, "", "", "", request.Type, by, 0, 0, minutes));
                    if (worked.Contains((person, day))) both.Add((person, day));
                }
            }
            file.WorkedOnTimeOff = both.Count;
            await AddReportedDaysAsync(companyId, query, zone, file, requests, sample, who);
        }

        /// <summary>
        /// Days somebody was reported sick or off with no approved request. They carry no hours, so they are only said,
        /// whatever the company pays, so that somebody makes the request.
        /// </summary>
        private async Task AddReportedDaysAsync(string companyId, PayrollQuery query, TimeZoneInfo zone, PayrollExportDto file,
            List<TimeOffRequest> requests, HashSet<int> sample, Func<int, Named> who)
        {
            // Told at the start of a long leave, or after it: no end to the search.
            var since = query.From.AddDays(-PlannedShiftService.LeaveLookbackDays).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var reports = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.EventDate >= since && (e.EventType == "sick" || e.EventType == "timeoff"))
                .Select(e => new { e.PersonId, e.EventType, e.EventDate, e.EventObject }).ToListAsync();

            IEnumerable<DateOnly> Days(DateTime first, DateTime last) =>
                Enumerable.Range(0, Math.Max(0, (last - first).Days + 1)).Select(i => DateOnly.FromDateTime(first.AddDays(i)));

            var asked = requests.SelectMany(r => Days(TimeOffDecisionService.CalendarDay(r.StartDate, zone), TimeOffDecisionService.CalendarDay(r.EndDate, zone))
                .Select(d => (r.PersonId, Day: d))).ToHashSet();
            var days = new HashSet<(int PersonId, bool Sick, DateOnly Day)>();

            foreach (var report in reports)
            {
                var person = report.PersonId;
                // The event an approved request leaves behind is the request itself.
                if (report.EventObject?.Contains("timeOffRequestId", StringComparison.OrdinalIgnoreCase) == true) continue;
                if (!query.SeesTimeOff && person != query.OwnPersonId) continue;
                if (!query.Scope.IsOwn(person) && !query.Scope.SeesPerson(person)) continue;

                var window = PlannedShiftService.ReportedDays(report.EventDate, report.EventObject, zone);
                var open = Days(window.Start, window.End.AddDays(-1))
                    .Where(d => d >= query.From && d <= query.To && !asked.Contains((person, d))).ToList();
                if (open.Count == 0) continue;
                if (who(person).Sample)
                {
                    sample.Add(person);
                    continue;
                }
                foreach (var day in open) days.Add((person, report.EventType == "sick", day));
            }

            foreach (var group in days.OrderBy(d => who(d.PersonId).Name, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.PersonId)
                         .ThenBy(d => d.Sick).ThenBy(d => d.Day).GroupBy(d => (d.PersonId, d.Sick)))
            {
                var (person, sick) = group.Key;
                var run = group.Select(d => d.Day).ToList();
                for (int first = 0, i = 1; i <= run.Count; i++)
                {
                    if (i < run.Count && run[i] == run[i - 1].AddDays(1)) continue;
                    file.TimeOffNotIncluded.Add(new PayrollTimeOffDto(person, who(person).Name, run[first], run[i - 1],
                        sick ? "Sick" : "TimeOff", sick ? "sick-no-request" : "off-no-request"));
                    first = i;
                }
            }
        }

        /// <summary>
        /// The minutes of each day inside the period, by the rule the request was counted with: 8 hours a weekday, or the
        /// hours of a part of a day. Null when the stored hours are another number and only some of the request is inside.
        /// </summary>
        private static List<(DateOnly Day, int Minutes)>? HoursByDay(TimeOffRequest request, DateTime first, DateTime last, DateOnly from, DateOnly to)
        {
            var partial = request.IsPartialDay && request.PartialStartTime.HasValue && request.PartialEndTime > request.PartialStartTime;
            decimal Rule(DateTime a, DateTime b) =>
                TimeOffDecisionService.Hours(a, b, partial, request.PartialStartTime, request.PartialEndTime);

            var all = Rule(first, last);
            var stored = request.HoursRequested ?? all;
            var inside = DateOnly.FromDateTime(first) >= from && DateOnly.FromDateTime(last) <= to;
            var days = Enumerable.Range(0, (last - first).Days + 1).Select(i => DateOnly.FromDateTime(first.AddDays(i))).ToList();

            if (stored == all && (!partial || days.Count == 1))
            {
                return days.Where(d => d >= from && d <= to)
                    .Select(d => (Day: d, Hours: Rule(d.ToDateTime(TimeOnly.MinValue), d.ToDateTime(TimeOnly.MinValue))))
                    .Where(d => d.Hours > 0)
                    .Select(d => (d.Day, (int)Math.Round(d.Hours * 60)))
                    .ToList();
            }
            if (!inside) return null;

            // All of it is inside, so the total is certain; it is spread over its weekdays.
            var total = (int)Math.Round(stored * 60);
            var on = days.Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
            if (partial || on.Count == 0) on = days.Take(1).ToList();
            return on.Select((d, i) => (d, total / on.Count + (i < total % on.Count ? 1 : 0))).Where(d => d.Item2 > 0).ToList();
        }

        private static void Fill(PayrollExportDto file, List<Piece> pieces, Func<int, Named> who, PayrollShape shape)
        {
            var people = pieces.Select(p => p.PersonId).Distinct()
                .OrderBy(id => who(id).Name, StringComparer.OrdinalIgnoreCase).ThenBy(id => id).ToList();
            var noCode = 0;

            foreach (var id in people)
            {
                var person = who(id);
                var mine = pieces.Where(p => p.PersonId == id)
                    .OrderBy(p => p.Day).ThenBy(p => p.TimeOffType).ThenBy(p => p.Site).ThenBy(p => p.CostCode, StringComparer.Ordinal)
                    .ToList();
                var regular = HoursRounding.Split(mine.Select(p => p.Regular).ToList());
                var overtime = HoursRounding.Split(mine.Select(p => p.Overtime).ToList());
                var off = HoursRounding.Split(mine.Select(p => p.TimeOff).ToList());
                var rows = mine.Select((p, i) => new PayrollRowDto
                {
                    PersonId = id, EmployeeNumber = person.Number, EmployeeName = person.Name, Date = p.Day,
                    Site = p.Site, CostCode = p.CostCode, CostCodeName = p.CostCodeName,
                    RegularHours = regular[i], OvertimeHours = overtime[i], TimeOffHours = off[i],
                    TimeOffType = p.TimeOffType, ApprovedBy = p.ApprovedBy,
                }).ToList();

                // Added up from the rounded days, so both shapes say the same hours.
                if (shape == PayrollShape.Totals)
                    rows = rows.GroupBy(r => (r.TimeOffType, r.CostCode, r.CostCodeName))
                        .OrderBy(g => g.Key.TimeOffType).ThenBy(g => g.Key.CostCode, StringComparer.Ordinal)
                        .Select(g => new PayrollRowDto
                        {
                            PersonId = id, EmployeeNumber = person.Number, EmployeeName = person.Name,
                            Site = Join(g.Select(r => r.Site)), CostCode = g.Key.CostCode, CostCodeName = g.Key.CostCodeName,
                            RegularHours = g.Sum(r => r.RegularHours), OvertimeHours = g.Sum(r => r.OvertimeHours),
                            TimeOffHours = g.Sum(r => r.TimeOffHours), TimeOffType = g.Key.TimeOffType,
                            ApprovedBy = Join(g.Select(r => r.ApprovedBy)),
                        }).ToList();

                file.Rows.AddRange(rows);
                noCode += mine.Where(p => p.TimeOffType == "" && p.CostCode == "").Sum(p => p.Regular + p.Overtime);
                if (person.Number == "") file.WithoutEmployeeNumber.Add(new PayrollPersonDto(id, person.Name));
            }

            file.People = people.Count;
            file.RegularHours = file.Rows.Sum(r => r.RegularHours);
            file.OvertimeHours = file.Rows.Sum(r => r.OvertimeHours);
            file.TimeOffHours = file.Rows.Sum(r => r.TimeOffHours);
            file.HoursWithoutCostCode = HoursRounding.Of(noCode);
        }

        private static string Join(IEnumerable<string> values) =>
            string.Join("; ", values.Where(v => v != "").Distinct().OrderBy(v => v, StringComparer.OrdinalIgnoreCase));
    }
}
