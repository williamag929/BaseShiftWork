using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public record ReplacementResult(ReplacementRequest? Request, int StatusCode, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

    public interface IReplacementService
    {
        /// <summary>
        /// Gives the shift to personId and closes the request, together. Rule warnings come back as 409
        /// until the caller repeats the call with acceptWarnings.
        /// </summary>
        Task<ReplacementResult> AcceptAsync(string companyId, int requestId, int personId, bool acceptWarnings, ActingPerson actor);
    }

    public class ReplacementService : IReplacementService
    {
        private const string AlreadyCovered = "This shift was already covered.";

        private readonly ShiftWorkContext _context;
        private readonly IScheduleValidationService _rules;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly PushNotificationService _push;
        private readonly IMemoryCache _cache;
        private readonly TimeProvider _time;
        private readonly ILogger<ReplacementService> _logger;

        public ReplacementService(
            ShiftWorkContext context, IScheduleValidationService rules, ICompanyTimeZoneService companyZone,
            PushNotificationService push, IMemoryCache cache, TimeProvider time, ILogger<ReplacementService> logger)
        {
            _context = context;
            _rules = rules;
            _companyZone = companyZone;
            _push = push;
            _cache = cache;
            _time = time;
            _logger = logger;
        }

        public async Task<ReplacementResult> AcceptAsync(string companyId, int requestId, int personId, bool acceptWarnings, ActingPerson actor)
        {
            var request = await _context.ReplacementRequests.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.RequestId == requestId);
            if (request == null) return Refused(404, "Replacement request not found.");
            if (request.Status == "Accepted") return Refused(409, AlreadyCovered);
            if (request.Status != "Open") return Refused(409, $"Request is already {request.Status}");

            // ShiftId holds a Schedule id: that is what the web sends when it opens a request.
            var schedule = await _context.Schedules.Include(s => s.Location)
                .FirstOrDefaultAsync(s => s.CompanyId == companyId && s.ScheduleId == request.ShiftId);
            if (schedule == null) return Refused(404, "The shift no longer exists.");
            if (string.Equals(schedule.Status, "void", StringComparison.OrdinalIgnoreCase)) return Refused(409, "This shift was cancelled.");

            var companyZone = await _companyZone.GetAsync(companyId);
            var zone = LineupTime.TryResolve(schedule.Location?.TimeZone, out var siteZone) ? siteZone : companyZone;
            if (LineupTime.WallToInstantUtc(schedule.EndDate, zone) <= _time.GetUtcNow().UtcDateTime) return Refused(409, "This shift has already ended.");

            var person = await _context.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person == null) return Refused(404, "Person not found.");
            if (!string.Equals(person.Status, "Active", StringComparison.OrdinalIgnoreCase)) return Refused(409, "This person isn't active.");
            if (schedule.PersonId == personId.ToString()) return Refused(409, "This person already has this shift.");
            if (await IsOnTimeOffAsync(companyId, personId, schedule, companyZone)) return Refused(409, "This person has approved time off.");

            var check = await _rules.ValidateSchedule(companyId, schedule, personId, schedule.ScheduleId);
            if (check.Errors.Count > 0) return new ReplacementResult(null, 409, check.Errors, check.Warnings);
            if (check.Warnings.Count > 0 && !acceptWarnings) return new ReplacementResult(null, 409, Array.Empty<string>(), check.Warnings);

            var previousPersonId = int.TryParse(schedule.PersonId, out var previous) && previous > 0 ? previous : (int?)null;
            var now = _time.GetUtcNow().UtcDateTime;

            schedule.PersonId = personId.ToString();
            schedule.UpdatedAt = now;
            schedule.UpdatedBy = actor.PersonId?.ToString() ?? actor.CompanyUserId;
            foreach (var shift in await _context.ScheduleShifts
                .Where(s => s.CompanyId == companyId && s.ScheduleId == schedule.ScheduleId && s.PersonId == previousPersonId).ToListAsync())
            {
                shift.PersonId = personId;
                shift.UpdatedAt = now;
            }
            request.Status = "Accepted";
            request.AcceptedBy = personId;
            request.AcceptedAt = now;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _context.ChangeTracker.Clear();
                return Refused(409, AlreadyCovered);
            }

            _cache.Remove($"schedules_{companyId}");
            _cache.Remove($"schedule_{companyId}_{schedule.ScheduleId}");
            await TellPeopleAsync(companyId, schedule, personId, person.Name, previousPersonId);
            return new ReplacementResult(request, 200, Array.Empty<string>(), check.Warnings);
        }

        private async Task<bool> IsOnTimeOffAsync(string companyId, int personId, Schedule schedule, TimeZoneInfo companyZone)
        {
            // One day of margin on each side: phone requests are stored as instants, not dates.
            var from = schedule.StartDate.Date.AddDays(-1);
            var to = schedule.EndDate.Date.AddDays(2);
            var approved = await _context.TimeOffRequests.AsNoTracking()
                .Where(t => t.CompanyId == companyId && t.PersonId == personId && t.Status == "Approved" && t.StartDate < to && t.EndDate >= from)
                .ToListAsync();

            return approved.Any(t =>
            {
                var firstDay = TimeOffDecisionService.CalendarDay(t.StartDate, companyZone);
                var lastDay = TimeOffDecisionService.CalendarDay(t.EndDate, companyZone);
                var partial = t.IsPartialDay && t.PartialStartTime.HasValue && t.PartialEndTime.HasValue;
                var start = partial ? firstDay + t.PartialStartTime!.Value : firstDay;
                var end = partial ? lastDay + t.PartialEndTime!.Value : lastDay.AddDays(1);
                return start < schedule.EndDate && end > schedule.StartDate;
            });
        }

        // The shift is already saved, so a push that fails must not look like a failed replacement.
        private async Task TellPeopleAsync(string companyId, Schedule schedule, int personId, string name, int? previousPersonId)
        {
            try
            {
                await _push.NotifyShiftAssignedAsync(companyId, personId, schedule.ScheduleId, schedule.StartDate);
                if (previousPersonId.HasValue)
                    await _push.NotifyShiftCoveredAsync(companyId, previousPersonId.Value, schedule.ScheduleId, schedule.StartDate, name);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Replacement saved for schedule {ScheduleId}, but a notification failed.", schedule.ScheduleId);
            }
        }

        private static ReplacementResult Refused(int statusCode, string error) => new(null, statusCode, new[] { error }, Array.Empty<string>());
    }
}
