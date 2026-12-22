using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public record TimeOffDecision(TimeOffRequest? Request, int StatusCode, string? Error);

    public interface ITimeOffDecisionService
    {
        /// <summary>8 hours per weekday, both dates included; a partial day counts its own hours.</summary>
        decimal CalculateHours(DateTime start, DateTime end, bool partial, TimeSpan? partialStart, TimeSpan? partialEnd);

        /// <summary>
        /// The calendar days a request means. The web sends dates (midnight UTC) and the phone sends
        /// instants, so an evening request in New York would otherwise fall on the next day.
        /// </summary>
        Task<(DateTime Start, DateTime End)> CalendarDaysAsync(string companyId, DateTime start, DateTime end);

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
