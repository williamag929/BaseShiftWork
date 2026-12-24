using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public record ReplacementResult(ReplacementRequest? Request, int StatusCode, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

    public interface IReplacementService
    {
        /// <summary>Why nobody can be asked to replace on this shift; null when somebody can.</summary>
        Task<ReplacementResult?> CannotOpenAsync(string companyId, int shiftId);

        /// <summary>The open request for the shift, made now if there is none: asking again adds to the same one.</summary>
        Task<ReplacementRequest> OpenRequestAsync(string companyId, int shiftId, string? notes);

        /// <summary>
        /// Gives the shift to personId and closes the request, together. Rule warnings come back as 409
        /// until the caller repeats the call with acceptWarnings.
        /// </summary>
        /// <param name="seen">For somebody answering an offer: <see cref="ReplacementService.VersionOf"/> of what they were shown.</param>
        Task<ReplacementResult> AcceptAsync(string companyId, int requestId, int personId, bool acceptWarnings, ActingPerson actor, string? seen = null);

        /// <summary>What personId would be given: the shift, or, once it is being worked, the rest of it.</summary>
        Task<(Schedule Wanted, bool IsRest)> WouldGetAsync(string companyId, Schedule shift, int personId);
    }

    public class ReplacementService : IReplacementService
    {
        public const string ShiftChanged = "The shift changed. Look at it again.";
        private const string AlreadyCovered = "This shift was already covered.";
        private const string AskYourManager = "You can't take this shift. Ask your manager.";
        private const string Cancelled = "This shift was cancelled.";

        private readonly ShiftWorkContext _context;
        private readonly ShiftNotices _notices;
        private readonly IScheduleValidationService _rules;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly PushNotificationService _push;
        private readonly IMemoryCache _cache;
        private readonly TimeProvider _time;
        private readonly ILogger<ReplacementService> _logger;
        private readonly ISeatRuleService _seats;
        private readonly IShiftLockService _locks;

        public ReplacementService(
            ShiftWorkContext context, IScheduleValidationService rules, ICompanyTimeZoneService companyZone,
            PushNotificationService push, IMemoryCache cache, TimeProvider time, ILogger<ReplacementService> logger, ShiftNotices notices,
            ISeatRuleService seats, IShiftLockService locks)
        {
            _context = context;
            _notices = notices;
            _rules = rules;
            _companyZone = companyZone;
            _push = push;
            _cache = cache;
            _time = time;
            _logger = logger;
            _seats = seats;
            _locks = locks;
        }

        public static string VersionOf(Schedule shift, bool isRest) =>
            $"{shift.StartDate:yyyyMMddHHmm}-{shift.EndDate:yyyyMMddHHmm}-{shift.LocationId}{(isRest ? "-rest" : "")}";

        public async Task<(Schedule Wanted, bool IsRest)> WouldGetAsync(string companyId, Schedule shift, int personId)
        {
            if (await _locks.RecordAsync(companyId, shift) != ShiftRecord.Punched) return (shift, false);
            var zone = ZoneOf(shift, await _companyZone.GetAsync(companyId));
            return (TheRest(shift, personId, zone, new ActingPerson(personId, null)), true);
        }

        public async Task<ReplacementResult?> CannotOpenAsync(string companyId, int shiftId)
        {
            var schedule = await ShiftAsync(companyId, shiftId);
            if (schedule == null) return Refused(404, "Shift not found.");
            if (string.Equals(schedule.Status, "void", StringComparison.OrdinalIgnoreCase)) return Refused(400, Cancelled);
            var zone = ZoneOf(schedule, await _companyZone.GetAsync(companyId));
            if (HasEnded(schedule, zone)) return Refused(400, "This shift has already ended, so a replacement can't be asked for.");
            return await RestIsTakenAsync(companyId, schedule, zone) ? Refused(400, AlreadyCovered) : null;
        }

        public async Task<ReplacementRequest> OpenRequestAsync(string companyId, int shiftId, string? notes)
        {
            await using var transaction = _context.Database.IsNpgsql() && _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync() : null;
            if (transaction != null)
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"shift-open|{companyId}|{shiftId}"}, 0))");

            var request = await _context.ReplacementRequests
                .Where(r => r.CompanyId == companyId && r.ShiftId == shiftId && r.Status == "Open")
                .OrderByDescending(r => r.RequestId).FirstOrDefaultAsync();
            if (request == null)
            {
                request = new ReplacementRequest { ShiftId = shiftId, CompanyId = companyId, Status = "Open", Notes = notes, CreatedAt = _time.GetUtcNow().UtcDateTime };
                _context.ReplacementRequests.Add(request);
                await _context.SaveChangesAsync();
                if (transaction != null) await transaction.CommitAsync();
            }
            return request;
        }

        // ShiftId holds a Schedule id: that is what the web sends when it opens a request.
        private Task<Schedule?> ShiftAsync(string companyId, int shiftId) =>
            _context.Schedules.Include(s => s.Location).FirstOrDefaultAsync(s => s.CompanyId == companyId && s.ScheduleId == shiftId);

        private static TimeZoneInfo ZoneOf(Schedule schedule, TimeZoneInfo companyZone) =>
            LineupTime.TryResolve(schedule.Location?.TimeZone, out var siteZone) ? siteZone : companyZone;

        private bool HasEnded(Schedule schedule, TimeZoneInfo zone) =>
            LineupTime.WallToInstantUtc(WorkSpan.Of(schedule.StartDate, schedule.EndDate).End, zone) <= _time.GetUtcNow().UtcDateTime;

        /// <summary>
        /// Whether somebody was already given the rest of this shift: a request accepted once its person had clocked in.
        /// One accepted before that handed the whole shift over, and its new person may leave half way too.
        /// </summary>
        private async Task<bool> RestIsTakenAsync(string companyId, Schedule shift, TimeZoneInfo zone)
        {
            var accepted = await _context.ReplacementRequests.AsNoTracking()
                .Where(r => r.CompanyId == companyId && r.ShiftId == shift.ScheduleId && r.Status == "Accepted" && r.AcceptedAt != null)
                .Select(r => r.AcceptedAt!.Value).ToListAsync();
            if (accepted.Count == 0 || await _locks.RecordAsync(companyId, shift) != ShiftRecord.Punched) return false;

            var span = WorkSpan.Of(shift.StartDate, shift.EndDate);
            // Well before the start, as far as the lock itself looks for a clock-in.
            var from = LineupTime.WallToInstantUtc(span.Start, zone).AddHours(-12);
            var until = LineupTime.WallToInstantUtc(span.End, zone);
            var personId = int.Parse(shift.PersonId);
            var punches = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventDate >= from && e.EventDate <= until
                    && PunchTypes.StoredVariants.Contains(e.EventType))
                .OrderBy(e => e.EventDate).Select(e => new { e.EventType, e.EventDate }).ToListAsync();
            var clockedIn = punches.LastOrDefault(p => PunchTypes.Normalize(p.EventType) == PunchTypes.ClockIn);
            return clockedIn != null && accepted.Any(at => at >= clockedIn.EventDate);
        }

        public async Task<ReplacementResult> AcceptAsync(string companyId, int requestId, int personId, bool acceptWarnings, ActingPerson actor, string? seen = null)
        {
            await using var alone = await OneAtATimeAsync(companyId, requestId, personId);

            var request = await _context.ReplacementRequests.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.RequestId == requestId);
            if (request == null) return Refused(404, "Replacement request not found.");
            if (request.Status == "Accepted") return Refused(409, AlreadyCovered);
            if (request.Status != "Open") return Refused(409, $"Request is already {request.Status}");

            var schedule = await ShiftAsync(companyId, request.ShiftId);
            if (schedule == null) return Refused(404, "The shift no longer exists.");
            if (string.Equals(schedule.Status, "void", StringComparison.OrdinalIgnoreCase)) return Refused(409, Cancelled);

            var companyZone = await _companyZone.GetAsync(companyId);
            var zone = ZoneOf(schedule, companyZone);
            if (HasEnded(schedule, zone)) return Refused(409, "This shift has already ended.");
            if (await RestIsTakenAsync(companyId, schedule, zone)) return Refused(409, AlreadyCovered);

            var person = await _context.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person == null) return Refused(404, "Person not found.");
            // Somebody taking the shift is not told what a manager should do about it.
            var candidate = actor.PersonId == personId;
            ReplacementResult No(string error) => Refused(409, candidate ? AskYourManager : error);

            if (!string.Equals(person.Status, "Active", StringComparison.OrdinalIgnoreCase)) return No("This person isn't active.");
            if (schedule.PersonId == personId.ToString()) return Refused(409, "This person already has this shift.");

            // Once worked, the shift stays with who worked it and the candidate gets one for the rest.
            var rest = await _locks.RecordAsync(companyId, schedule) == ShiftRecord.Punched
                ? TheRest(schedule, personId, zone, actor)
                : null;
            if (seen != null && seen != VersionOf(schedule, rest != null)) return Refused(409, ShiftChanged);
            // A yes given to other facts is not the manager's to confirm: they ask again.
            if (!candidate && await _context.ShiftOffers.AsNoTracking().AnyAsync(o => o.CompanyId == companyId && o.RequestId == requestId
                    && o.PersonId == personId && o.Answer == ShiftOffer.Asked
                    && (o.Holder != schedule.PersonId || o.StartDate != schedule.StartDate || o.EndDate != schedule.EndDate || o.LocationId != schedule.LocationId)))
                return Refused(409, ShiftChanged);
            var wanted = rest ?? schedule;
            if (await IsOnTimeOffAsync(companyId, personId, wanted, companyZone)) return No("This person has approved time off.");

            var incoming = rest ?? new Schedule
            {
                CompanyId = companyId, PersonId = personId.ToString(), LocationId = schedule.LocationId,
                StartDate = schedule.StartDate, EndDate = schedule.EndDate, Status = schedule.Status,
            };
            if (await ShiftChangeRules.RefusalAsync(_seats, _locks, companyId, rest == null ? schedule : null, incoming) is { } refusal)
                return No(ShiftChangeRules.Message(refusal));

            var check = await _rules.ValidateSchedule(companyId, wanted, personId, rest == null ? schedule.ScheduleId : null);
            if (check.Errors.Count > 0) return new ReplacementResult(null, 409, check.Errors, check.Warnings);
            if (check.Warnings.Count > 0 && !acceptWarnings) return new ReplacementResult(null, 409, Array.Empty<string>(), check.Warnings);

            var previousPersonId = int.TryParse(schedule.PersonId, out var previous) && previous > 0 ? previous : (int?)null;
            var now = _time.GetUtcNow().UtcDateTime;

            if (rest == null)
            {
                schedule.PersonId = personId.ToString();
                schedule.UpdatedAt = now;
                schedule.UpdatedBy = actor.PersonId?.ToString() ?? actor.CompanyUserId;
                foreach (var shift in await _context.ScheduleShifts
                    .Where(s => s.CompanyId == companyId && s.ScheduleId == schedule.ScheduleId && s.PersonId == previousPersonId).ToListAsync())
                {
                    shift.PersonId = personId;
                    shift.UpdatedAt = now;
                }
            }
            else
            {
                _context.Schedules.Add(rest);
                await EndAtClockOutAsync(companyId, schedule, rest, previousPersonId, zone, actor);
            }
            request.Status = "Accepted";
            request.AcceptedBy = personId;
            request.AcceptedAt = now;

            // Every "notify candidates" opens a new request, so the same shift can have several.
            foreach (var other in await _context.ReplacementRequests
                .Where(r => r.CompanyId == companyId && r.ShiftId == request.ShiftId && r.RequestId != requestId && r.Status == "Open").ToListAsync())
            {
                other.Status = "Cancelled";
            }

            try
            {
                await _context.SaveChangesAsync();
                if (alone != null) await alone.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _context.ChangeTracker.Clear();
                return Refused(409, AlreadyCovered);
            }

            _cache.Remove($"schedules_{companyId}");
            _cache.Remove($"schedule_{companyId}_{schedule.ScheduleId}");
            if (rest == null) _notices.Drop(companyId, $"schedule:{schedule.ScheduleId}");
            await TellPeopleAsync(companyId, rest ?? schedule, schedule.ScheduleId, personId, person.Name, previousPersonId);
            return new ReplacementResult(request, 200, Array.Empty<string>(), check.Warnings);
        }

        /// <summary>
        /// One person takes one shift at a time, and a shift is taken by one person at a time: nobody edits it between
        /// the checks and the save.
        /// </summary>
        private async Task<IDbContextTransaction?> OneAtATimeAsync(string companyId, int requestId, int personId)
        {
            if (!_context.Database.IsNpgsql() || _context.Database.CurrentTransaction != null) return null;

            var transaction = await _context.Database.BeginTransactionAsync();
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"shift-take|{companyId}|{personId}"}, 0))");
            var shiftId = await _context.ReplacementRequests.AsNoTracking()
                .Where(r => r.CompanyId == companyId && r.RequestId == requestId).Select(r => r.ShiftId).FirstOrDefaultAsync();
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Schedules\" WHERE \"ScheduleId\" = {shiftId} AND \"CompanyId\" = {companyId} FOR UPDATE");
            return transaction;
        }

        /// <summary>From now, to the five minutes before, until the shift was to end.</summary>
        private Schedule TheRest(Schedule shift, int personId, TimeZoneInfo zone, ActingPerson actor)
        {
            var span = WorkSpan.Of(shift.StartDate, shift.EndDate);
            var now = TimeZoneInfo.ConvertTimeFromUtc(_time.GetUtcNow().UtcDateTime, zone);
            var from = now.Date.AddMinutes((int)now.TimeOfDay.TotalMinutes / 5 * 5);
            return new Schedule
            {
                CompanyId = shift.CompanyId, PersonId = personId.ToString(), Name = shift.Name, LocationId = shift.LocationId,
                AreaId = shift.AreaId, CrewId = shift.CrewId, TaskShiftId = shift.TaskShiftId, Description = shift.Description,
                Color = shift.Color, Type = shift.Type, TimeZone = shift.TimeZone, Status = shift.Status,
                StartDate = DateTime.SpecifyKind(from > span.Start ? from : span.Start, shift.StartDate.Kind),
                EndDate = DateTime.SpecifyKind(span.End, shift.EndDate.Kind),
                CreatedBy = actor.PersonId?.ToString() ?? actor.CompanyUserId, CreatedAt = _time.GetUtcNow().UtcDateTime,
            };
        }

        /// <summary>Whoever left has a clock-out; without one the end is the manager's to say.</summary>
        private async Task EndAtClockOutAsync(string companyId, Schedule shift, Schedule rest, int? personId, TimeZoneInfo zone, ActingPerson actor)
        {
            var span = WorkSpan.Of(shift.StartDate, shift.EndDate);
            var from = LineupTime.WallToInstantUtc(span.Start, zone);
            var now = _time.GetUtcNow().UtcDateTime;
            var punches = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventDate >= from && e.EventDate <= now
                    && PunchTypes.StoredVariants.Contains(e.EventType))
                .OrderBy(e => e.EventDate).Select(e => new { e.EventType, e.EventDate }).ToListAsync();
            var last = punches.LastOrDefault();
            if (last == null || PunchTypes.Normalize(last.EventType) != PunchTypes.ClockOut) return;

            var left = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(last.EventDate, DateTimeKind.Utc), zone);
            left = left.AddTicks(-(left.Ticks % TimeSpan.TicksPerMinute));
            if (left <= span.Start || left >= span.End) return;

            var end = DateTime.SpecifyKind(left, shift.EndDate.Kind);
            shift.EndDate = end;
            shift.UpdatedAt = now;
            shift.UpdatedBy = actor.PersonId?.ToString() ?? actor.CompanyUserId;
            foreach (var part in await _context.ScheduleShifts
                .Where(s => s.CompanyId == companyId && s.ScheduleId == shift.ScheduleId && s.EndDate > end).ToListAsync())
            {
                // One that begins after they left was never theirs to do: it goes with the rest.
                if (part.StartDate < end) part.EndDate = end;
                else if (part.PersonId == personId)
                {
                    part.Schedule = rest;
                    part.PersonId = int.Parse(rest.PersonId);
                }
                part.UpdatedAt = now;
            }
        }

        private async Task<bool> IsOnTimeOffAsync(string companyId, int personId, Schedule schedule, TimeZoneInfo companyZone)
        {
            var approved = await TimeOffDecisionService.ApprovedNear(_context, companyId, personId, schedule.StartDate, schedule.EndDate).ToListAsync();
            return approved.Any(t => TimeOffDecisionService.Window(t, companyZone).Overlaps(schedule.StartDate, schedule.EndDate));
        }

        // The shift is already saved, so a push that fails must not look like a failed replacement.
        private async Task TellPeopleAsync(string companyId, Schedule schedule, int leftId, int personId, string name, int? previousPersonId)
        {
            // A draft is the manager's until it is published.
            if (!ShiftSnapshot.IsVisible(schedule.Status)) return;
            try
            {
                await _push.NotifyShiftAssignedAsync(companyId, personId, schedule.ScheduleId, schedule.StartDate);
                if (previousPersonId.HasValue)
                    await _push.NotifyShiftCoveredAsync(companyId, previousPersonId.Value, leftId, schedule.StartDate, name);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Replacement saved for schedule {ScheduleId}, but a notification failed.", schedule.ScheduleId);
            }
        }

        private static ReplacementResult Refused(int statusCode, string error) => new(null, statusCode, new[] { error }, Array.Empty<string>());
    }
}
