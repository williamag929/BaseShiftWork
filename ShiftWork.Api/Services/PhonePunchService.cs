using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public interface IPhonePunchService
    {
        Task<PhonePunchResponse> PunchAsync(string companyId, int personId, PhonePunchRequest request, bool allowed = true);
    }

    public class PhonePunchRejectedException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }

        public PhonePunchRejectedException(int statusCode, string code, string message) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }

    /// <summary>
    /// The tablet's rules for a punch that was kept and sent later: its own time within limits, one record however
    /// often it is sent, and no refusal for arriving after the person's status changed. Odd days are the office's.
    /// </summary>
    public class PhonePunchService : IPhonePunchService
    {
        private readonly ShiftWorkContext _context;
        private readonly IShiftEventService _shiftEventService;
        private readonly string _bucket;

        public PhonePunchService(ShiftWorkContext context, IShiftEventService shiftEventService, IConfiguration configuration)
        {
            _context = context;
            _shiftEventService = shiftEventService;
            _bucket = PhotoFile.Bucket(configuration);
        }

        public async Task<PhonePunchResponse> PunchAsync(string companyId, int personId, PhonePunchRequest request, bool allowed = true)
        {
            var type = PunchTypes.Normalize(request.EventType);
            if (type is not (PunchTypes.ClockIn or PunchTypes.ClockOut))
                throw new PhonePunchRejectedException(400, "BAD_TYPE", "eventType must be clockin or clockout.");
            if (request.EventLogId == Guid.Empty)
                throw new PhonePunchRejectedException(400, "EVENT_ID_MISSING", "eventLogId is required.");
            if (!await _context.Persons.AnyAsync(p => p.PersonId == personId && p.CompanyId == companyId))
                throw new PhonePunchRejectedException(403, "NOT_AN_EMPLOYEE", "You are not an employee of this company.");

            await using var only = await DevicePunches.LockAsync(_context, companyId, personId);

            var now = DateTime.UtcNow;
            var (correction, kept) = PunchTime.Read(request.EventDate, request.SentAt, now);
            var offset = (int)correction.TotalSeconds;

            var existing = await _context.ShiftEvents.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EventLogId == request.EventLogId);
            if (existing != null)
            {
                if (existing.CompanyId != companyId || existing.PersonId != personId)
                    throw new PhonePunchRejectedException(409, "EVENT_ID_CONFLICT", "This event id was already used for a different punch.");
                await AnswerAsync(existing.EventLogId);
                if (only != null) await only.CommitAsync();
                return ToResponse(existing, repeated: false, offset);
            }
            var alreadyHeld = await _context.KioskRefusedPunches
                .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.EventLogId == request.EventLogId);
            if (alreadyHeld != null)
            {
                await DevicePunches.KeepAnswersAsync(_context, alreadyHeld, personId, request.Answers);
                if (only != null) await only.CommitAsync();
                throw Refused();
            }

            var tapped = request.EventDate is { } at ? PunchTime.Utc(at) + correction : now;
            var photo = PhotoLinks.IsOurs(request.PhotoUrl, _bucket) ? request.PhotoUrl : null;
            var siteId = request.LocationId;

            // Every refusal leaves the punch where the office sees it.
            async Task Hold(string reason)
            {
                var held = await DevicePunches.HoldForOfficeAsync(_context, new KioskRefusedPunch
                {
                    CompanyId = companyId, PersonId = personId, EventLogId = request.EventLogId, EventType = type,
                    EventDate = tapped, LocationId = siteId, KioskDevice = DevicePunches.Cut(request.Device, 200),
                    PhotoUrl = DevicePunches.Cut(photo, 2048), GeoLocation = DevicePunches.Cut(request.GeoLocation, 200),
                    AnswersJson = Given() is { } given ? await KioskAnswers.ForHoldingAsync(_context, companyId, given) : null,
                    Tablet = DevicePunches.PhoneSource, Reason = reason, RecordedAt = now,
                });
                if (!held) throw new PhonePunchRejectedException(429, "punch_try_later", "Too many punches at once. It will be sent again.");
                if (only != null) await only.CommitAsync();
            }

            var siteKnown = siteId is not { } named || await _context.Locations.AnyAsync(l => l.LocationId == named && l.CompanyId == companyId);
            // Before anything else that could be wrong with it: the office reads why it was not counted.
            if (await DevicePunches.IsInactiveAsync(_context, companyId, personId))
            {
                if (!siteKnown) siteId = null;
                await Hold("inactive");
                throw Refused();
            }

            DateTime eventDate;
            try
            {
                eventDate = PunchTime.Resolve(tapped, now);
            }
            catch (ArgumentException)
            {
                await Hold(tapped > now ? "future" : "too_old");
                throw Refused();
            }

            if (!siteKnown)
            {
                siteId = null;
                await Hold("unknown_site");
                throw new PhonePunchRejectedException(404, "SITE_NOT_FOUND", "This site is not in your company. The office has the punch.");
            }
            if (!allowed)
            {
                await Hold("no_permission");
                throw Refused();
            }

            var dto = new ShiftEventDto
            {
                EventLogId = request.EventLogId, EventDate = eventDate, EventType = type, CompanyId = companyId,
                PersonId = personId, LocationId = siteId, GeoLocation = request.GeoLocation,
                PhotoUrl = photo, KioskDevice = request.Device, EventObject = DevicePunches.ClockNote(correction),
            };
            try
            {
                await _shiftEventService.EnsureNfcNotRequiredAsync(dto);
            }
            catch (NfcRequiredException ex)
            {
                await Hold("nfc_required");
                throw new PhonePunchRejectedException(403, NfcRequiredException.Code, ex.Message);
            }

            var same = await DevicePunches.FindSameAsync(_context, companyId, personId, type, eventDate);
            if (same != null)
            {
                await AnswerAsync(same.EventLogId);
                if (only != null) await only.CommitAsync();
                return ToResponse(same, repeated: true, offset);
            }

            ShiftEvent created;
            if (kept)
            {
                created = await _shiftEventService.RecordKeptPunchAsync(dto);
            }
            else
            {
                try
                {
                    created = await _shiftEventService.CreateShiftEventAsync(dto);
                }
                catch (InvalidOperationException)
                {
                    var clockIn = type == PunchTypes.ClockIn;
                    await Hold(clockIn ? "already_in" : "not_in");
                    throw clockIn
                        ? new PhonePunchRejectedException(409, "ALREADY_ON_SHIFT", "You are already clocked in. The office has this punch.")
                        : new PhonePunchRejectedException(409, "NOT_ON_SHIFT", "You are not clocked in. The office has this punch.");
                }
            }
            await AnswerAsync(created.EventLogId);
            if (only != null) await only.CommitAsync();
            return ToResponse(created, repeated: false, offset);

            IEnumerable<GivenAnswer>? Given() =>
                request.Answers is { Count: > 0 } list ? list.Select(a => new GivenAnswer(a.KioskQuestionId, a.AnswerText)) : null;

            // Answers that came with the punch itself; the same rules as any other answers.
            async Task AnswerAsync(Guid punchId)
            {
                if (Given() is not { } given) return;
                await KioskAnswers.AddAsync(_context, companyId, punchId, given);
                await _context.SaveChangesAsync();
            }
        }

        // One answer for both reasons, as on the tablet: the reason is in the office.
        private static PhonePunchRejectedException Refused() =>
            new(403, "punch_refused", "This punch was not accepted. The office has it.");

        private static PhonePunchResponse ToResponse(ShiftEvent e, bool repeated, int clockOffsetSeconds) => new()
        {
            ClockOffsetSeconds = clockOffsetSeconds,
            EventLogId = e.EventLogId,
            EventType = PunchTypes.Normalize(e.EventType) ?? string.Empty,
            EventDate = e.EventDate,
            LocationId = e.LocationId,
            GeofenceStatus = e.GeofenceStatus ?? "Unknown",
            Repeated = repeated,
        };
    }
}
