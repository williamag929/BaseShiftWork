using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using System;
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

        public PhonePunchService(ShiftWorkContext context, IShiftEventService shiftEventService, IConfiguration configuration)
        {
            _context = context;
            _shiftEventService = shiftEventService;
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

            var existing = await _context.ShiftEvents.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EventLogId == request.EventLogId);
            if (existing != null)
            {
                if (existing.CompanyId != companyId || existing.PersonId != personId)
                    throw new PhonePunchRejectedException(409, "EVENT_ID_CONFLICT", "This event id was already used for a different punch.");
                return ToResponse(existing, repeated: false);
            }
            if (await _context.KioskRefusedPunches.AnyAsync(r => r.CompanyId == companyId && r.EventLogId == request.EventLogId))
                throw Refused();

            if (request.LocationId is { } site &&
                !await _context.Locations.AnyAsync(l => l.LocationId == site && l.CompanyId == companyId))
                throw new PhonePunchRejectedException(404, "SITE_NOT_FOUND", "This site is not in your company.");

            var now = DateTime.UtcNow;
            DateTime eventDate;
            try
            {
                eventDate = PunchTime.Resolve(request.EventDate, now);
            }
            catch (ArgumentException)
            {
                var tapped = DateTime.SpecifyKind(request.EventDate!.Value, DateTimeKind.Utc);
                await DevicePunches.HoldForOfficeAsync(_context, new KioskRefusedPunch
                {
                    CompanyId = companyId, PersonId = personId, EventLogId = request.EventLogId, EventType = type,
                    EventDate = tapped, LocationId = request.LocationId, KioskDevice = DevicePunches.Cut(request.Device, 200),
                    PhotoUrl = DevicePunches.Cut(request.PhotoUrl, 2048), GeoLocation = DevicePunches.Cut(request.GeoLocation, 200),
                    Tablet = string.Empty, Reason = tapped > now ? "future" : "too_old", RecordedAt = now,
                });
                if (only != null) await only.CommitAsync();
                throw Refused();
            }

            var dto = new ShiftEventDto
            {
                EventLogId = request.EventLogId, EventDate = eventDate, EventType = type, CompanyId = companyId,
                PersonId = personId, LocationId = request.LocationId, GeoLocation = request.GeoLocation,
                PhotoUrl = request.PhotoUrl, KioskDevice = request.Device,
            };
            try
            {
                await _shiftEventService.EnsureNfcNotRequiredAsync(dto);
            }
            catch (NfcRequiredException ex)
            {
                throw new PhonePunchRejectedException(403, NfcRequiredException.Code, ex.Message);
            }

            var same = await DevicePunches.FindSameAsync(_context, companyId, personId, type, eventDate);
            if (same != null) return ToResponse(same, repeated: true);

            var created = await _shiftEventService.RecordKeptPunchAsync(dto);
            if (only != null) await only.CommitAsync();
            return ToResponse(created, repeated: false);
        }

        // One answer for both reasons, as on the tablet: the reason is in the office.
        private static PhonePunchRejectedException Refused() =>
            new(403, "punch_refused", "This punch was not accepted. The office has it.");

        private static PhonePunchResponse ToResponse(ShiftEvent e, bool repeated) => new()
        {
            EventLogId = e.EventLogId,
            EventType = PunchTypes.Normalize(e.EventType) ?? string.Empty,
            EventDate = e.EventDate,
            LocationId = e.LocationId,
            GeofenceStatus = e.GeofenceStatus ?? "Unknown",
            Repeated = repeated,
        };
    }
}
