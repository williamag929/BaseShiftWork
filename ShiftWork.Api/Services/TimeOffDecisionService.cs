using System;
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

        public decimal CalculateHours(DateTime start, DateTime end, bool partial, TimeSpan? partialStart, TimeSpan? partialEnd)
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
            if (approve && await OverlapsApprovedAsync(request)) return new TimeOffDecision(null, 409, "This person already has approved time off on those days.");

            try
            {
                // Requests saved before the 8-hours-per-weekday rule still hold clock time between dates.
                var (start, end) = await CalendarDaysAsync(companyId, request.StartDate, request.EndDate);
                var hours = CalculateHours(start, end, request.IsPartialDay, request.PartialStartTime, request.PartialEndTime);

                await using var transaction = await _context.Database.BeginTransactionAsync();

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
