using AutoMapper;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;

namespace ShiftWork.Api.Services
{
    public class ShiftEventService : IShiftEventService
    {
        private readonly ShiftWorkContext _context;
        private readonly IMapper _mapper;
        private readonly IPeopleService _peopleService;
        private readonly ICompanySettingsService _settingsService;

        public ShiftEventService(ShiftWorkContext context, IMapper mapper, IPeopleService peopleService, ICompanySettingsService settingsService)
        {
            _context = context;
            _mapper = mapper;
            _peopleService = peopleService;
            _settingsService = settingsService;
        }

        public Task<ShiftEvent> CreateShiftEventAsync(ShiftEventDto shiftEventDto) => CreateAsync(shiftEventDto, checkTransition: true);

        public Task<ShiftEvent> RecordKeptPunchAsync(ShiftEventDto shiftEventDto) => CreateAsync(shiftEventDto, checkTransition: false);

        public async Task<bool> HoldRefusedPhonePunchAsync(ShiftEventDto dto, string reason)
        {
            if (!await _context.Persons.AnyAsync(p => p.PersonId == dto.PersonId && p.CompanyId == dto.CompanyId)) return true;
            var type = PunchTypes.Normalize(dto.EventType)!;
            var at = PunchTime.Utc(dto.EventDate);

            await using var only = await DevicePunches.LockAsync(_context, dto.CompanyId!, dto.PersonId);
            // Older apps send no id, or a new one each try: the same tap is known by its time.
            var from = at - DevicePunches.SameTap;
            var to = at + DevicePunches.SameTap;
            var listed = await _context.KioskRefusedPunches.AnyAsync(r => r.CompanyId == dto.CompanyId && r.PersonId == dto.PersonId
                && r.EventType == type && r.EventDate > from && r.EventDate < to);
            var held = listed || await DevicePunches.HoldForOfficeAsync(_context, new KioskRefusedPunch
            {
                CompanyId = dto.CompanyId!, PersonId = dto.PersonId,
                EventLogId = dto.EventLogId == Guid.Empty ? Guid.NewGuid() : dto.EventLogId,
                EventType = type, EventDate = at,
                LocationId = dto.LocationId, KioskDevice = DevicePunches.Cut(dto.KioskDevice, 200),
                PhotoUrl = DevicePunches.Cut(dto.PhotoUrl, 2048), GeoLocation = DevicePunches.Cut(dto.GeoLocation, 200),
                Tablet = DevicePunches.PhoneSource, Reason = reason, RecordedAt = DateTime.UtcNow,
            });
            if (only != null) await only.CommitAsync();
            return held;
        }

        private async Task<ShiftEvent> CreateAsync(ShiftEventDto shiftEventDto, bool checkTransition)
        {
            var shiftEvent = _mapper.Map<ShiftEvent>(shiftEventDto);
            shiftEvent.CreatedAt = DateTime.UtcNow;
            shiftEvent.EventDate = shiftEventDto.EventDate == default ? DateTime.UtcNow : shiftEventDto.EventDate;
            // Ensure PhotoUrl from DTO is preserved even if mapper configuration changes
            shiftEvent.PhotoUrl = shiftEventDto.PhotoUrl;
            shiftEvent.EventType = PunchTypes.Normalize(shiftEvent.EventType);

            // Tenant guard: a punch can only be recorded for a person of the same company.
            if (shiftEvent.PersonId > 0)
            {
                var personCompanyId = await _context.Persons
                    .Where(p => p.PersonId == shiftEvent.PersonId)
                    .Select(p => p.CompanyId)
                    .FirstOrDefaultAsync();
                if (personCompanyId != null && personCompanyId != shiftEvent.CompanyId)
                {
                    throw new PersonNotInCompanyException(shiftEvent.PersonId, shiftEvent.CompanyId);
                }
            }

            // Held until the status is updated, or two requests at once would both pass the guard below.
            await using var only = shiftEvent.PersonId > 0 && shiftEvent.EventType is PunchTypes.ClockIn or PunchTypes.ClockOut
                ? await DevicePunches.LockAsync(_context, shiftEvent.CompanyId!, shiftEvent.PersonId)
                : null;

            // Idempotency guard: prevent double clock-in/out based on current StatusShiftWork
            if (checkTransition && shiftEvent.PersonId > 0 && !string.IsNullOrWhiteSpace(shiftEvent.EventType))
            {
                var currentStatus = await _peopleService.GetPersonStatusShiftWork(shiftEvent.PersonId);
                var isOnShift = !string.IsNullOrEmpty(currentStatus) && currentStatus.StartsWith("OnShift", StringComparison.OrdinalIgnoreCase);
                var isOffShift = string.IsNullOrEmpty(currentStatus) || currentStatus.StartsWith("OffShift", StringComparison.OrdinalIgnoreCase);
                var allowManualClockOut = false;
                if (!string.IsNullOrWhiteSpace(shiftEvent.EventObject))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(shiftEvent.EventObject);
                        if (doc.RootElement.TryGetProperty("manualClockOut", out var manualFlag) && manualFlag.ValueKind == JsonValueKind.True)
                        {
                            allowManualClockOut = true;
                        }
                    }
                    catch
                    {
                        // ignore malformed JSON
                    }
                }

                if (string.Equals(shiftEvent.EventType, "clockin", StringComparison.OrdinalIgnoreCase))
                {
                    if (isOnShift)
                    {
                        var allowManualClockIn = false;
                        if (!string.IsNullOrWhiteSpace(shiftEvent.EventObject))
                        {
                            try
                            {
                                using var doc = JsonDocument.Parse(shiftEvent.EventObject);
                                if (doc.RootElement.TryGetProperty("manualClockIn", out var manualFlag) && manualFlag.ValueKind == JsonValueKind.True)
                                {
                                    allowManualClockIn = true;
                                }
                            }
                            catch
                            {
                                // ignore malformed JSON
                            }
                        }

                        if (!allowManualClockIn)
                        {
                            throw new InvalidOperationException("Person is already OnShift. Duplicate clock-in prevented.");
                        }
                    }
                }
                else if (string.Equals(shiftEvent.EventType, "clockout", StringComparison.OrdinalIgnoreCase))
                {
                    if (isOffShift && !allowManualClockOut)
                    {
                        // StatusShiftWork may be stale (e.g. auto-clockout race). Check actual events as fallback.
                        var lastClockIn = await _context.ShiftEvents
                            .Where(e => e.PersonId == shiftEvent.PersonId && e.EventType == "clockin")
                            .OrderByDescending(e => e.EventDate)
                            .FirstOrDefaultAsync();
                        var hasOpenClockIn = false;
                        if (lastClockIn != null)
                        {
                            var clockOutAfter = await _context.ShiftEvents
                                .Where(e => e.PersonId == shiftEvent.PersonId && e.EventType == "clockout" && e.EventDate >= lastClockIn.EventDate)
                                .FirstOrDefaultAsync();
                            hasOpenClockIn = clockOutAfter == null;
                        }
                        if (!hasOpenClockIn)
                        {
                            throw new InvalidOperationException("Person is not currently OnShift. Duplicate clock-out or invalid transition prevented.");
                        }
                    }
                }
            }

            _context.ShiftEvents.Add(shiftEvent);
            await _context.SaveChangesAsync();

            // Update person status + geofence check based on shift event
            // unless a manager is filling in an old punch: a later one already says where the person is now.
            var isOldManualPunch = shiftEvent.EventObject?.Contains("\"manualClock", StringComparison.Ordinal) == true
                && await _context.ShiftEvents.AnyAsync(e => e.PersonId == shiftEvent.PersonId && e.CompanyId == shiftEvent.CompanyId
                    && e.EventDate > shiftEvent.EventDate && (e.EventType == PunchTypes.ClockIn || e.EventType == PunchTypes.ClockOut));
            if (!isOldManualPunch) await ApplyStatusAndGeofenceAsync(shiftEvent, shiftEventDto.LocationId);

            // Handle sick/timeoff events: open overlapping shifts for this person
            if (!string.IsNullOrEmpty(shiftEvent.EventType) &&
                (shiftEvent.EventType.Equals("sick", StringComparison.OrdinalIgnoreCase) ||
                 shiftEvent.EventType.Equals("timeoff", StringComparison.OrdinalIgnoreCase)))
            {
                DateTime? startWindow = null;
                DateTime? endWindow = null;
                if (!string.IsNullOrEmpty(shiftEvent.EventObject))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(shiftEvent.EventObject);
                        var root = doc.RootElement;
                        if (root.TryGetProperty("start", out var s) && root.TryGetProperty("end", out var e))
                        {
                            if (DateTime.TryParse(s.GetString(), out var startParsed)) startWindow = startParsed.ToUniversalTime();
                            if (DateTime.TryParse(e.GetString(), out var endParsed)) endWindow = endParsed.ToUniversalTime();
                        }
                    }
                    catch
                    {
                        // ignore malformed JSON
                    }
                }
                if (!startWindow.HasValue || !endWindow.HasValue)
                {
                    var date = shiftEvent.EventDate.Date;
                    startWindow = date;
                    endWindow = date.AddDays(1);
                }

                var overlappingShifts = await _context.ScheduleShifts
                    .Where(ss => ss.PersonId == shiftEvent.PersonId &&
                                 ss.StartDate < endWindow.Value && ss.EndDate > startWindow.Value)
                    .ToListAsync();
                foreach (var ss in overlappingShifts)
                {
                    ss.Status = "open";
                }
                if (overlappingShifts.Count > 0)
                {
                    await _context.SaveChangesAsync();
                }
            }

            if (only != null) await only.CommitAsync();
            return shiftEvent;
        }

        private static DateTime ConvertUtcWallClockToUtcInstant(DateTime utcWallClockTime, string? timeZoneId)
        {
            var tz = ResolveTimeZoneInfo(timeZoneId);
            var unspecifiedWallClock = DateTime.SpecifyKind(utcWallClockTime, DateTimeKind.Unspecified);
            try
            {
                return TimeZoneInfo.ConvertTimeToUtc(unspecifiedWallClock, tz);
            }
            catch
            {
                // Defensive fallback for invalid wall-clock instants (for example, DST spring-forward gaps).
                return DateTime.SpecifyKind(utcWallClockTime, DateTimeKind.Utc);
            }
        }

        private static TimeZoneInfo ResolveTimeZoneInfo(string? timeZoneId)
        {
            if (string.IsNullOrWhiteSpace(timeZoneId))
            {
                return TimeZoneInfo.Utc;
            }

            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            }
            catch
            {
                if (OperatingSystem.IsWindows() && TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId))
                {
                    try
                    {
                        return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
                    }
                    catch
                    {
                    }
                }
                else if (!OperatingSystem.IsWindows() && TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZoneId, out var ianaId))
                {
                    try
                    {
                        return TimeZoneInfo.FindSystemTimeZoneById(ianaId);
                    }
                    catch
                    {
                    }
                }

                return TimeZoneInfo.Utc;
            }
        }

        public async Task<ShiftEvent?> GetShiftEventByIdAsync(string companyId, Guid id)
        {
            return await _context.ShiftEvents
                .FirstOrDefaultAsync(e => e.EventLogId == id && e.CompanyId == companyId);
        }

        public async Task<IEnumerable<ShiftEvent>> GetShiftEventsByPersonIdAsync(string companyId, int personId)
        {
            return await _context.ShiftEvents
                .Where(e => e.CompanyId == companyId && e.PersonId == personId)
                .ToListAsync();
        }

        public async Task<IEnumerable<ShiftEvent>> GetShiftEventsByCompanyIdAsync(string companyId)
        {
            return await _context.ShiftEvents
                .Where(e => e.CompanyId == companyId)
                .ToListAsync();
        }

        public async Task<IEnumerable<ShiftEvent>> GetShiftEventsByEventTypeAsync(string companyId, string eventType)
        {
            return await _context.ShiftEvents
                .Where(e => e.CompanyId == companyId && e.EventType == eventType)
                .ToListAsync();
        }

        public async Task<ShiftEvent?> UpdateShiftEventAsync(string companyId, Guid id, ShiftEventDto shiftEventDto)
        {
            var existing = await GetShiftEventByIdAsync(companyId, id);
            if (existing == null)
            {
                return null;
            }

            // Map allowed fields from DTO onto existing entity. The key and tenant never change:
            // an update must not move an event to another company or re-key it.
            _mapper.Map(shiftEventDto, existing);
            existing.EventLogId = id;
            existing.CompanyId = companyId;
            existing.EventType = PunchTypes.Normalize(existing.EventType);

            await _context.SaveChangesAsync();
            return existing;
        }

        public async Task<bool> DeleteShiftEventAsync(string companyId, Guid id)
        {
            var existing = await GetShiftEventByIdAsync(companyId, id);
            if (existing == null)
            {
                return false;
            }

            _context.ShiftEvents.Remove(existing);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> EnsureAutoClockOutForPersonAsync(string companyId, int personId, DateTime? nowUtc = null)
        {
            var settings = await _settingsService.GetOrCreateSettings(companyId);
            if (settings.AutoClockOutAfter <= 0)
            {
                return false;
            }

            var now = nowUtc ?? DateTime.UtcNow;

            var lastClockIn = await _context.ShiftEvents
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventType == "clockin")
                .OrderByDescending(e => e.EventDate)
                .FirstOrDefaultAsync();

            if (lastClockIn == null)
            {
                return false;
            }

            var lastClockOutAfter = await _context.ShiftEvents
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventType == "clockout" && e.EventDate >= lastClockIn.EventDate)
                .OrderByDescending(e => e.EventDate)
                .FirstOrDefaultAsync();

            if (lastClockOutAfter != null)
            {
                return false;
            }

            var autoClockOutAt = lastClockIn.EventDate.AddHours(settings.AutoClockOutAfter);
            if (autoClockOutAt > now)
            {
                return false;
            }

            var autoEvent = new ShiftEvent
            {
                EventLogId = Guid.NewGuid(),
                CompanyId = companyId,
                PersonId = personId,
                EventType = "clockout",
                EventDate = autoClockOutAt,
                CreatedAt = now,
                Description = "Auto clock-out",
                EventObject = "{\"autoClockOut\":true}"
            };

            _context.ShiftEvents.Add(autoEvent);
            await _context.SaveChangesAsync();

            await _peopleService.UpdatePersonStatusShiftWork(personId, "OffShift");
            return true;
        }

        public async Task EnsureNfcNotRequiredAsync(ShiftEventDto shiftEventDto)
        {
            var isClockEvent = PunchTypes.Normalize(shiftEventDto.EventType) is PunchTypes.ClockIn or PunchTypes.ClockOut;
            if (!isClockEvent)
            {
                return;
            }

            var locationId = shiftEventDto.LocationId;
            if (!locationId.HasValue)
            {
                var eventDate = shiftEventDto.EventDate == default ? DateTime.UtcNow : shiftEventDto.EventDate;
                locationId = (await FindScheduleShiftForDayAsync(shiftEventDto.PersonId, eventDate))?.LocationId;
            }
            if (!locationId.HasValue)
            {
                return;
            }

            var location = await _context.Locations.AsNoTracking()
                .FirstOrDefaultAsync(l => l.LocationId == locationId.Value && l.CompanyId == shiftEventDto.CompanyId);
            if (location is { RequireNfc: true })
            {
                throw new NfcRequiredException(location.Name);
            }
        }

        // "Today" is an overlap check on the UTC day to avoid timezone date mismatches.
        private async Task<ScheduleShift?> FindScheduleShiftForDayAsync(int personId, DateTime eventDateUtc)
        {
            var startOfDayUtc = eventDateUtc.Date;
            var endOfDayUtc = startOfDayUtc.AddDays(1);
            return await _context.ScheduleShifts
                .Include(ss => ss.Location)
                .Where(ss => ss.PersonId == personId &&
                             ss.StartDate < endOfDayUtc &&
                             ss.EndDate > startOfDayUtc)
                .OrderBy(ss => ss.StartDate)
                .FirstOrDefaultAsync();
        }

        public async Task ApplyStatusAndGeofenceAsync(ShiftEvent shiftEvent, int? explicitLocationId)
        {
            if (shiftEvent.PersonId <= 0)
            {
                return;
            }

            // Use an overlap check for "today" in UTC to avoid timezone date mismatches.
            var nowUtc = shiftEvent.EventDate;
            var scheduleShift = await FindScheduleShiftForDayAsync(shiftEvent.PersonId, nowUtc);

            string status = "";
            // Determine status based on shift event type and schedule shift
            if (scheduleShift != null)
            {
                if (string.Equals(shiftEvent.EventType, "clockin", StringComparison.OrdinalIgnoreCase))
                {
                    // Schedule start is stored as UTC wall-clock; convert to a real UTC instant using company/location timezone.
                    var companyTimeZone = await _context.Companies
                        .Where(c => c.CompanyId == shiftEvent.CompanyId)
                        .Select(c => c.TimeZone)
                        .FirstOrDefaultAsync();
                    var effectiveTimeZone = scheduleShift.Location?.TimeZone ?? companyTimeZone ?? "UTC";
                    var scheduleStartUtcInstant = ConvertUtcWallClockToUtcInstant(scheduleShift.StartDate, effectiveTimeZone);
                    var diffMinutes = (nowUtc - scheduleStartUtcInstant).TotalMinutes;
                    string timing;
                    if (diffMinutes > 5)
                    {
                        timing = "Late";
                    }
                    else if (diffMinutes < -5)
                    {
                        timing = "Early";
                    }
                    else
                    {
                        timing = "OnTime";
                    }
                    status = $"OnShift:{timing}";
                }
                else if (string.Equals(shiftEvent.EventType, "clockout", StringComparison.OrdinalIgnoreCase))
                {
                    status = "OffShift";
                }
            }
            else
            {
                if (string.Equals(shiftEvent.EventType, "clockin", StringComparison.OrdinalIgnoreCase))
                {
                    // No schedule found overlapping today; mark as OnShift with NoSchedule detail
                    status = "OnShift:NoSchedule";
                }
                else if (string.Equals(shiftEvent.EventType, "clockout", StringComparison.OrdinalIgnoreCase))
                {
                    status = "OffShift";
                }
            }

            // A punch that arrives late says nothing about where the person is now.
            var isOutOfDate = await _context.ShiftEvents.AnyAsync(e => e.CompanyId == shiftEvent.CompanyId && e.PersonId == shiftEvent.PersonId
                && e.EventLogId != shiftEvent.EventLogId && e.EventDate > shiftEvent.EventDate && PunchTypes.StoredVariants.Contains(e.EventType));
            if (!string.IsNullOrEmpty(status) && !isOutOfDate)
            {
                // Update ShiftWork status (kiosk-specific) instead of general person status
                await _peopleService.UpdatePersonStatusShiftWork(shiftEvent.PersonId, status);
            }

            // Geofence check: prefer an explicit target location (kiosk devices are enrolled to a
            // fixed site), else fall back to the resolved schedule's location (mobile clock-ins,
            // which don't send an explicit LocationId today).
            Location? targetLocation;
            if (explicitLocationId.HasValue)
            {
                targetLocation = explicitLocationId == scheduleShift?.LocationId
                    ? scheduleShift?.Location
                    : await _context.Locations.FirstOrDefaultAsync(l =>
                        l.LocationId == explicitLocationId.Value && l.CompanyId == shiftEvent.CompanyId);
                // A site id from another company is ignored rather than stored on this tenant's event.
                if (targetLocation == null &&
                    await _context.Locations.AnyAsync(l => l.LocationId == explicitLocationId.Value))
                {
                    explicitLocationId = null;
                }
            }
            else
            {
                targetLocation = scheduleShift?.Location;
            }

            shiftEvent.LocationId = explicitLocationId ?? scheduleShift?.LocationId;

            if (targetLocation != null)
            {
                var siteCoords = GeoUtils.ParseCoordinates(targetLocation.GeoCoordinates);
                var deviceCoords = GeoUtils.ParseCoordinates(shiftEvent.GeoLocation);
                if (siteCoords.HasValue && deviceCoords.HasValue)
                {
                    var distance = GeoUtils.DistanceMeters(
                        siteCoords.Value.Lat, siteCoords.Value.Lon,
                        deviceCoords.Value.Lat, deviceCoords.Value.Lon);
                    shiftEvent.GeofenceDistanceMeters = distance;
                    shiftEvent.GeofenceStatus = distance <= targetLocation.RatioMax ? "Inside" : "Outside";
                }
                else
                {
                    shiftEvent.GeofenceStatus = "Unknown";
                }
            }
            else
            {
                shiftEvent.GeofenceStatus = "Unknown";
            }

            await _context.SaveChangesAsync();
        }

        public async Task<ShiftEvent?> ReviewGeofenceFlagAsync(string companyId, Guid eventLogId, int? reviewerPersonId)
        {
            var shiftEvent = await _context.ShiftEvents
                .FirstOrDefaultAsync(e => e.EventLogId == eventLogId && e.CompanyId == companyId);
            if (shiftEvent == null)
            {
                return null;
            }

            shiftEvent.GeofenceReviewedAt = DateTime.UtcNow;
            shiftEvent.GeofenceReviewedByPersonId = reviewerPersonId;

            await _context.SaveChangesAsync();
            return shiftEvent;
        }
    }
}
