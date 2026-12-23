using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public interface INfcPunchService
    {
        Task<NfcPunchResponse> PunchAsync(string companyId, int personId, NfcPunchRequest request, bool allowed = true);
    }

    public class NfcPunchService : INfcPunchService
    {
        public const string TapDescription = "NFC tap";
        public static readonly TimeSpan RepeatTapWindow = DevicePunches.SameTap;

        private static readonly string[] ClockVariants = PunchTypes.StoredVariants
            .Where(v => PunchTypes.Normalize(v) is PunchTypes.ClockIn or PunchTypes.ClockOut).ToArray();

        private readonly ShiftWorkContext _context;
        private readonly IShiftEventService _shiftEventService;
        private readonly IPeopleService _peopleService;
        private readonly IMemoryCache _cache;

        public NfcPunchService(ShiftWorkContext context, IShiftEventService shiftEventService, IPeopleService peopleService, IMemoryCache cache)
        {
            _context = context;
            _shiftEventService = shiftEventService;
            _peopleService = peopleService;
            _cache = cache;
        }

        public async Task<NfcPunchResponse> PunchAsync(string companyId, int personId, NfcPunchRequest request, bool allowed = true)
        {
            if (string.IsNullOrWhiteSpace(request.TagKey))
                throw new NfcPunchRejectedException(400, "TAG_MISSING", "The tag link has no key.");
            if (request.EventLogId == Guid.Empty)
                throw new NfcPunchRejectedException(400, "EVENT_ID_MISSING", "eventLogId is required.");

            var isEmployee = await _context.Persons.AsNoTracking()
                .AnyAsync(p => p.PersonId == personId && p.CompanyId == companyId);
            if (!isEmployee)
                throw new NfcPunchRejectedException(403, "NOT_AN_EMPLOYEE", "You are not an employee of this company.");

            await using var only = await DevicePunches.LockAsync(_context, companyId, personId);

            var now = DateTime.UtcNow;
            var (correction, kept) = PunchTime.Read(request.EventDate, request.SentAt, now);
            var offset = (int)correction.TotalSeconds;

            // A retried request returns the original punch instead of recording a second one.
            var existing = await _context.ShiftEvents.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EventLogId == request.EventLogId);
            if (existing != null)
                return await ExistingResultAsync(existing, companyId, personId, offset);
            var alreadyHeld = await _context.KioskRefusedPunches
                .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.EventLogId == request.EventLogId);
            if (alreadyHeld != null)
            {
                await DevicePunches.KeepAnswersAsync(_context, alreadyHeld, personId, request.Answers);
                if (only != null) await only.CommitAsync();
                throw Refused();
            }

            var tapped = request.EventDate is { } at ? PunchTime.Utc(at) + correction : now;
            var location = await _context.Locations
                .FirstOrDefaultAsync(l => l.NfcTagKey == request.TagKey && l.CompanyId == companyId);

            // Every refusal of a tap with a believable time leaves it where the office sees it.
            async Task Hold(string reason)
            {
                var held = await DevicePunches.HoldForOfficeAsync(_context, new KioskRefusedPunch
                {
                    CompanyId = companyId, PersonId = personId, EventLogId = request.EventLogId,
                    EventType = await TypeAtAsync(companyId, personId, tapped), EventDate = tapped, LocationId = location?.LocationId,
                    KioskDevice = DevicePunches.Cut(request.Device, 200), GeoLocation = DevicePunches.Cut(request.GeoLocation, 200),
                    AnswersJson = request.Answers is { Count: > 0 } ? JsonSerializer.Serialize(request.Answers) : null,
                    Tablet = DevicePunches.PhoneSource, Reason = reason, RecordedAt = now,
                });
                if (!held) throw new NfcPunchRejectedException(429, "punch_try_later", "Too many punches at once. It will be sent again.");
                if (only != null) await only.CommitAsync();
            }

            DateTime eventDate = tapped;
            string? timeProblem = null;
            try
            {
                eventDate = PunchTime.Resolve(tapped, now);
            }
            catch (ArgumentException ex)
            {
                timeProblem = ex.Message;
            }

            // Before anything else that could be wrong with it: the office reads why it was not counted.
            if (await DevicePunches.IsInactiveAsync(_context, companyId, personId))
            {
                await Hold("inactive");
                throw Refused();
            }
            if (location == null)
            {
                await Hold("unknown_tag");
                throw new NfcPunchRejectedException(404, "TAG_NOT_FOUND", "This tag is not linked to a site in your company.");
            }
            if (timeProblem != null)
            {
                await Hold(tapped > now ? "future" : "too_old");
                throw new NfcPunchRejectedException(400, "EVENT_DATE_INVALID", timeProblem);
            }
            if (!allowed)
            {
                await Hold("no_permission");
                throw Refused();
            }

            // Phones can report one physical tap twice, and people tap again when unsure. With no Undo,
            // that second tap would clock them straight back out, so it returns the first punch instead.
            // By the time of the tap, not of arrival: taps kept without signal arrive together.
            var from = eventDate - RepeatTapWindow;
            var to = eventDate + RepeatTapWindow;
            var near = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventDate > from && e.EventDate < to
                            && ClockVariants.Contains(e.EventType))
                .ToListAsync();
            // The same punch made another way (the tablet, the app's button) counts once, wherever it was.
            var elsewhere = near.Where(e => e.Description != TapDescription)
                .OrderBy(e => (e.EventDate - eventDate).Duration()).FirstOrDefault();
            var recentTap = near.Where(e => e.Description == TapDescription && e.LocationId == location.LocationId)
                .OrderByDescending(e => e.CreatedAt).FirstOrDefault() ?? elsewhere;
            if (recentTap != null)
                return ToResponse(recentTap, location, repeated: true, offset);

            // A tap kept for later is read by what was recorded before it; the status is about now.
            string type;
            if (kept)
            {
                type = await TypeAtAsync(companyId, personId, eventDate);
            }
            else
            {
                var status = await _peopleService.GetPersonStatusShiftWork(personId);
                type = status?.StartsWith("OnShift", StringComparison.OrdinalIgnoreCase) == true ? PunchTypes.ClockOut : PunchTypes.ClockIn;
            }

            var dto = new ShiftEventDto
            {
                EventLogId = request.EventLogId,
                EventDate = eventDate,
                EventType = type,
                CompanyId = companyId,
                PersonId = personId,
                Description = TapDescription,
                KioskDevice = request.Device,
                GeoLocation = request.GeoLocation,
                LocationId = location.LocationId,
                EventObject = DevicePunches.ClockNote(correction),
            };

            ShiftEvent created;
            try
            {
                created = kept
                    ? await _shiftEventService.RecordKeptPunchAsync(dto)
                    : await _shiftEventService.CreateShiftEventAsync(dto);
            }
            catch (InvalidOperationException ex)
            {
                await Hold(type == PunchTypes.ClockIn ? "already_in" : "not_in");
                throw new NfcPunchRejectedException(409, "TRANSITION_CONFLICT", ex.Message);
            }
            catch (DbUpdateException)
            {
                // A concurrent retry with the same eventLogId was saved first: answer with that one.
                if (only != null) await only.RollbackAsync();
                _context.ChangeTracker.Clear();
                var winner = await _context.ShiftEvents.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.EventLogId == request.EventLogId);
                if (winner == null) throw;
                return await ExistingResultAsync(winner, companyId, personId, offset);
            }

            location.NfcLastTappedAt = now;
            await _context.SaveChangesAsync();
            if (only != null) await only.CommitAsync();
            // Same keys LocationsController caches under, so the admin form shows the new "Last tapped".
            _cache.Remove($"locations_{companyId}");
            _cache.Remove($"location_{companyId}_{location.LocationId}");

            return ToResponse(created, location, repeated: false, offset);
        }

        private async Task<string> TypeAtAsync(string companyId, int personId, DateTime at)
        {
            var since = at - WorkedTimeCalculator.MaxShift;
            var last = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventDate > since && e.EventDate <= at
                            && ClockVariants.Contains(e.EventType))
                .OrderByDescending(e => e.EventDate)
                .Select(e => e.EventType)
                .FirstOrDefaultAsync();
            return PunchTypes.Normalize(last) == PunchTypes.ClockIn ? PunchTypes.ClockOut : PunchTypes.ClockIn;
        }

        private async Task<NfcPunchResponse> ExistingResultAsync(ShiftEvent existing, string companyId, int personId, int offset)
        {
            if (existing.CompanyId != companyId || existing.PersonId != personId)
                throw new NfcPunchRejectedException(409, "EVENT_ID_CONFLICT", "This event id was already used for a different punch.");

            var location = existing.LocationId.HasValue
                ? await _context.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.LocationId == existing.LocationId.Value)
                : null;
            return ToResponse(existing, location, repeated: false, offset);
        }

        private static NfcPunchRejectedException Refused() =>
            new(403, "punch_refused", "This punch was not accepted. The office has it.");

        private static NfcPunchResponse ToResponse(ShiftEvent e, Location? location, bool repeated, int clockOffsetSeconds) => new()
        {
            ClockOffsetSeconds = clockOffsetSeconds,
            EventLogId = e.EventLogId,
            EventType = e.EventType ?? string.Empty,
            EventDate = e.EventDate,
            LocationId = location?.LocationId ?? e.LocationId ?? 0,
            LocationName = location?.Name ?? string.Empty,
            GeofenceStatus = e.GeofenceStatus ?? "Unknown",
            Repeated = repeated,
        };
    }
}
