using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public record TimeOffDecision(TimeOffRequest? Request, int StatusCode, string? Error);

    /// <summary>A shift the person had on those days that is now somebody else's.</summary>
    public record GivenAwayShift(DateTime Start, string PersonName);

    public record TimeOffUndo(TimeOffRequest? Request, int StatusCode, string? Error, IReadOnlyList<GivenAwayShift> GivenAway, string? Code = null);

    public readonly record struct TimeOffWindow(DateTime Start, DateTime End)
    {
        public bool Overlaps(DateTime start, DateTime end) => Start < end && End > start;
    }

    public interface ITimeOffDecisionService
    {
        /// <summary>8 hours per weekday, both dates included; a partial day counts its own hours.</summary>
        decimal CalculateHours(DateTime start, DateTime end, bool partial, TimeSpan? partialStart, TimeSpan? partialEnd);

        /// <summary>
        /// The calendar days a request means. The web sends dates (midnight UTC) and the phone sends
        /// instants, so an evening request in New York would otherwise fall on the next day.
        /// </summary>
        Task<(DateTime Start, DateTime End)> CalendarDaysAsync(string companyId, DateTime start, DateTime end);

        /// <summary>True when the person already has approved time off in that window.</summary>
        Task<bool> OverlapsApprovedAsync(TimeOffRequest request);

        Task<TimeOffDecision> DecideAsync(string companyId, int requestId, bool approve, string? notes, ActingPerson actor);

        /// <summary>Cancels a request still waiting. Somebody else's takes the permission to decide.</summary>
        Task<TimeOffDecision> CancelAsync(string companyId, int requestId, ActingPerson actor, bool mayDecide);

        /// <summary>Takes back an approval: the request is cancelled and its hours returned. Shifts are not moved.</summary>
        /// <param name="confirm">Needed once the days are over: the person may really have stayed away.</param>
        Task<TimeOffUndo> UndoAsync(string companyId, int requestId, string? reason, bool confirm, ActingPerson actor, SiteScope sites);

        /// <summary>Today's PTO balance of the people whose pending request would use it.</summary>
        Task<IReadOnlyDictionary<int, decimal>> PendingBalancesAsync(string companyId, IEnumerable<TimeOffRequest> requests);
    }

    public class TimeOffDecisionService : ITimeOffDecisionService
    {
        private const decimal HoursPerDay = 8m;

        private readonly ShiftWorkContext _context;
        private readonly IPtoService _pto;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;
        private readonly ILogger<TimeOffDecisionService> _logger;

        public TimeOffDecisionService(ShiftWorkContext context, IPtoService pto, ICompanyTimeZoneService companyZone, TimeProvider time, ILogger<TimeOffDecisionService> logger)
        {
            _context = context;
            _pto = pto;
            _companyZone = companyZone;
            _time = time;
            _logger = logger;
        }

        public decimal CalculateHours(DateTime start, DateTime end, bool partial, TimeSpan? partialStart, TimeSpan? partialEnd) =>
            Hours(start, end, partial, partialStart, partialEnd);

        internal static decimal Hours(DateTime start, DateTime end, bool partial, TimeSpan? partialStart, TimeSpan? partialEnd)
        {
            if (end.Date < start.Date) throw new ArgumentException("The last day is before the first day.");
            if (partial && partialStart.HasValue && partialEnd.HasValue)
            {
                if (partialEnd <= partialStart) throw new ArgumentException("The end time is before the start time.");
                return Math.Round((decimal)(partialEnd.Value - partialStart.Value).TotalHours, 2);
            }

            var weekdays = 0;
            for (var day = start.Date; day <= end.Date; day = day.AddDays(1))
            {
                if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) weekdays++;
            }
            return weekdays * HoursPerDay;
        }

        public async Task<(DateTime Start, DateTime End)> CalendarDaysAsync(string companyId, DateTime start, DateTime end)
        {
            var zone = await _companyZone.GetAsync(companyId);
            return (CalendarDay(start, zone), CalendarDay(end, zone));
        }

        internal static DateTime CalendarDay(DateTime value, TimeZoneInfo zone) => value.TimeOfDay == TimeSpan.Zero
            ? value.Date
            : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), zone).Date;

        /// <summary>The wall-clock time a request covers. The last day is included, so a one-day request is not empty.</summary>
        internal static TimeOffWindow Window(TimeOffRequest request, TimeZoneInfo zone)
        {
            var firstDay = CalendarDay(request.StartDate, zone);
            var lastDay = CalendarDay(request.EndDate, zone);
            return request.IsPartialDay && request.PartialStartTime.HasValue && request.PartialEndTime.HasValue
                ? new TimeOffWindow(firstDay + request.PartialStartTime.Value, lastDay + request.PartialEndTime.Value)
                : new TimeOffWindow(firstDay, lastDay.AddDays(1));
        }

        // One day of margin on each side: phone requests are stored as instants, not dates.
        internal static IQueryable<TimeOffRequest> ApprovedNear(ShiftWorkContext context, string companyId, int personId, DateTime start, DateTime end)
        {
            var from = start.Date.AddDays(-1);
            var to = end.Date.AddDays(2);
            return context.TimeOffRequests.AsNoTracking()
                .Where(t => t.CompanyId == companyId && t.PersonId == personId && t.Status == "Approved" && t.StartDate < to && t.EndDate >= from);
        }

        public async Task<bool> OverlapsApprovedAsync(TimeOffRequest request)
        {
            var zone = await _companyZone.GetAsync(request.CompanyId);
            var window = Window(request, zone);
            var approved = await ApprovedNear(_context, request.CompanyId, request.PersonId, request.StartDate, request.EndDate).ToListAsync();
            return approved.Any(t => t.TimeOffRequestId != request.TimeOffRequestId && Window(t, zone).Overlaps(window.Start, window.End));
        }

        public async Task<TimeOffDecision> DecideAsync(string companyId, int requestId, bool approve, string? notes, ActingPerson actor)
        {
            var request = await _context.TimeOffRequests
                .FirstOrDefaultAsync(t => t.CompanyId == companyId && t.TimeOffRequestId == requestId);
            if (request == null) return new TimeOffDecision(null, 404, "Time off request not found.");
            if (request.Status != "Pending") return new TimeOffDecision(null, 409, $"Request is already {request.Status}");

            try
            {
                // Requests saved before the 8-hours-per-weekday rule still hold clock time between dates.
                var (start, end) = await CalendarDaysAsync(companyId, request.StartDate, request.EndDate);
                var hours = CalculateHours(start, end, request.IsPartialDay, request.PartialStartTime, request.PartialEndTime);

                await using var transaction = await _context.Database.BeginTransactionAsync();
                // One approval of a person at a time, so two of the same days can't both find nothing approved.
                if (approve && _context.Database.IsNpgsql())
                    await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"time-off|{companyId}|{request.PersonId}"}, 0))");
                if (approve && await OverlapsApprovedAsync(request)) return new TimeOffDecision(null, 409, "This person already has approved time off on those days.");

                // First, because ApplyTimeOff saves by itself: if it fails nothing else has been touched.
                if (approve && hours > 0 && UsesPto(request.Type))
                {
                    var (before, after) = await _pto.ApplyTimeOff(companyId, request.PersonId, hours, $"TimeOff #{request.TimeOffRequestId} ({request.Type})");
                    request.PtoBalanceBefore = before;
                    request.PtoBalanceAfter = after;
                }

                var now = _time.GetUtcNow().UtcDateTime;
                request.HoursRequested = hours;
                request.Status = approve ? "Approved" : "Denied";
                request.ApprovedBy = actor.PersonId;
                request.ApprovedByCompanyUserId = actor.CompanyUserId;
                request.ApprovedAt = now;
                request.ApprovalNotes = notes;
                if (approve) _context.ShiftEvents.Add(ToEvent(request, companyId, now));

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return new TimeOffDecision(request, 200, null);
            }
            catch (ArgumentException ex)
            {
                return new TimeOffDecision(null, 400, ex.Message);
            }
            catch (DbUpdateConcurrencyException)
            {
                _context.ChangeTracker.Clear();
                return new TimeOffDecision(null, 409, "Someone else already decided this request.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Time off request {RequestId} was not decided; nothing was saved.", requestId);
                _context.ChangeTracker.Clear();
                return new TimeOffDecision(null, 500, "The decision wasn't saved. Try again.");
            }
        }

        public async Task<TimeOffDecision> CancelAsync(string companyId, int requestId, ActingPerson actor, bool mayDecide)
        {
            var request = await _context.TimeOffRequests
                .FirstOrDefaultAsync(t => t.CompanyId == companyId && t.TimeOffRequestId == requestId);
            if (request == null) return new TimeOffDecision(null, 404, "Time off request not found.");
            if (actor.PersonId != request.PersonId && !mayDecide) return new TimeOffDecision(null, 403, "Only who decides time off can cancel somebody else's request.");
            if (request.Status != "Pending") return new TimeOffDecision(null, 409, $"Request is already {request.Status}");

            request.Status = "Cancelled";
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _context.ChangeTracker.Clear();
                return new TimeOffDecision(null, 409, "Someone else already decided this request.");
            }
            return new TimeOffDecision(request, 204, null);
        }

        public async Task<TimeOffUndo> UndoAsync(string companyId, int requestId, string? reason, bool confirm, ActingPerson actor, SiteScope sites)
        {
            TimeOffUndo Refused(int status, string error) => new(null, status, error, Array.Empty<GivenAwayShift>());

            var request = await _context.TimeOffRequests
                .FirstOrDefaultAsync(t => t.CompanyId == companyId && t.TimeOffRequestId == requestId);
            if (request == null) return Refused(404, "Time off request not found.");
            if (request.Status != "Approved") return Refused(409, $"Request is {request.Status}, not Approved.");

            var zone = await _companyZone.GetAsync(companyId);
            if (!confirm && CalendarDay(request.EndDate, zone) < TimeZoneInfo.ConvertTimeFromUtc(_time.GetUtcNow().UtcDateTime, zone).Date)
                return Refused(409, "Those days are over. Confirm to undo it anyway.") with { Code = "days_over" };

            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var who = actor.PersonId is { } personId
                    ? await _context.Persons.Where(p => p.CompanyId == companyId && p.PersonId == personId).Select(p => p.Name).FirstOrDefaultAsync()
                    : await _context.CompanyUsers.Where(u => u.CompanyId == companyId && u.CompanyUserId == actor.CompanyUserId).Select(u => u.DisplayName != null && u.DisplayName != "" ? u.DisplayName : u.Email).FirstOrDefaultAsync();
                var note = $"\u21a9 {who}, {_time.GetUtcNow():yyyy-MM-dd}" + (string.IsNullOrWhiteSpace(reason) ? "" : $": {reason.Trim()}");
                request.ApprovalNotes = string.IsNullOrWhiteSpace(request.ApprovalNotes) ? note : $"{request.ApprovalNotes}\n{note}";
                request.Status = "Cancelled";
                // Saved first: a second undo at the same moment stops here, before any hours move.
                await _context.SaveChangesAsync();

                await _pto.ReturnTimeOff(companyId, request.PersonId, requestId);
                await CloseCoverAsync(companyId, request, zone);

                var mark = $"\"timeOffRequestId\":{requestId}}}";
                _context.ShiftEvents.RemoveRange(await _context.ShiftEvents
                    .Where(e => e.CompanyId == companyId && e.PersonId == request.PersonId && e.EventType == "timeoff" && e.EventObject != null && e.EventObject.Contains(mark))
                    .ToListAsync());

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _context.ChangeTracker.Clear();
                return Refused(409, "Someone else already changed this request.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "The approval of time off request {RequestId} was not undone; nothing was saved.", requestId);
                _context.ChangeTracker.Clear();
                return Refused(500, "The change wasn't saved. Try again.");
            }

            return new TimeOffUndo(request, 200, null, await GivenAwayAsync(companyId, request, sites));
        }

        /// <summary>The person is back, so nobody is still asked to take their shifts of those days.</summary>
        private async Task CloseCoverAsync(string companyId, TimeOffRequest request, TimeZoneInfo zone)
        {
            var window = Window(request, zone);
            var person = request.PersonId.ToString();
            var from = window.Start.AddDays(-1);
            var theirs = (await _context.Schedules.AsNoTracking()
                    .Where(s => s.CompanyId == companyId && s.PersonId == person && s.StartDate >= from && s.StartDate < window.End)
                    .Select(s => new { s.ScheduleId, s.StartDate, s.EndDate }).ToListAsync())
                .Where(s => { var span = WorkSpan.Of(s.StartDate, s.EndDate); return window.Overlaps(span.Start, span.End); })
                .Select(s => s.ScheduleId).ToList();
            var open = await _context.ReplacementRequests
                .Where(r => r.CompanyId == companyId && theirs.Contains(r.ShiftId) && r.Status == "Open").ToListAsync();
            foreach (var replacement in open) replacement.Status = "Cancelled";
        }

        /// <summary>Read from the history of changes, so a shift deleted and made again for somebody else is not seen.</summary>
        private async Task<IReadOnlyList<GivenAwayShift>> GivenAwayAsync(string companyId, TimeOffRequest request, SiteScope sites)
        {
            var was = request.PersonId.ToString();
            var since = request.ApprovedAt ?? DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
            var moved = await _context.AuditHistories.AsNoTracking()
                .Where(a => a.CompanyId == companyId && a.FieldName == "PersonId" && a.OldValue == was && a.ActionDate >= since
                    && (a.EntityName == "Schedule" || a.EntityName == "ScheduleShift"))
                .Select(a => new { a.EntityName, a.EntityId }).ToListAsync();
            if (moved.Count == 0) return Array.Empty<GivenAwayShift>();

            List<int> Ids(string entity) => moved.Where(m => m.EntityName == entity)
                .Select(m => int.TryParse(m.EntityId, out var id) ? id : 0).Distinct().ToList();
            var scheduleIds = Ids("Schedule");
            var shiftIds = Ids("ScheduleShift");

            var window = Window(request, await _companyZone.GetAsync(companyId));
            var schedules = await _context.Schedules.AsNoTracking()
                .Where(s => s.CompanyId == companyId && scheduleIds.Contains(s.ScheduleId) && s.StartDate < window.End && s.EndDate > window.Start)
                .Select(s => new { s.PersonId, s.StartDate, s.LocationId, s.Status }).ToListAsync();
            var shifts = await _context.ScheduleShifts.AsNoTracking()
                .Where(s => s.CompanyId == companyId && shiftIds.Contains(s.ScheduleShiftId) && s.StartDate < window.End && s.EndDate > window.Start)
                .Select(s => new { s.PersonId, s.StartDate, s.LocationId, s.Status }).ToListAsync();

            var now = schedules.Select(s => (PersonId: int.TryParse(s.PersonId, out var id) ? id : 0, s.StartDate, LocationId: (int?)s.LocationId, s.Status))
                .Concat(shifts.Select(s => (s.PersonId, s.StartDate, LocationId: (int?)s.LocationId, s.Status)))
                .Where(s => s.PersonId != request.PersonId && sites.Sees(s.LocationId))
                .Where(s => s.Status?.ToLowerInvariant() is not ("void" or "voided" or "cancelled"))
                .GroupBy(s => (s.PersonId, s.StartDate)).Select(g => g.Key).OrderBy(s => s.StartDate).ToList();

            var holders = now.Select(s => s.PersonId).Distinct().ToList();
            var names = await _context.Persons.Where(p => p.CompanyId == companyId && holders.Contains(p.PersonId))
                .ToDictionaryAsync(p => p.PersonId, p => p.Name);
            return now.Where(s => names.ContainsKey(s.PersonId)).Select(s => new GivenAwayShift(s.StartDate, names[s.PersonId])).ToList();
        }

        public async Task<IReadOnlyDictionary<int, decimal>> PendingBalancesAsync(string companyId, IEnumerable<TimeOffRequest> requests)
        {
            var balances = new Dictionary<int, decimal>();
            foreach (var personId in requests.Where(r => r.Status == "Pending" && UsesPto(r.Type)).Select(r => r.PersonId).Distinct())
                balances[personId] = await _pto.PeekBalance(companyId, personId);
            return balances;
        }

        private static bool UsesPto(string type) =>
            string.Equals(type, "Vacation", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "PTO", StringComparison.OrdinalIgnoreCase);

        private static ShiftEvent ToEvent(TimeOffRequest request, string companyId, DateTime now) => new()
        {
            EventDate = now,
            EventType = "timeoff",
            CompanyId = companyId,
            PersonId = request.PersonId,
            EventObject = JsonSerializer.Serialize(new { start = request.StartDate, end = request.EndDate, timeOffRequestId = request.TimeOffRequestId }),
            Description = $"Time off approved: {request.Type}",
            CreatedAt = now,
        };
    }
}
