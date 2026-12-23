using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
    /// <summary>
    /// Defines the contract for the location service.
    /// </summary>
    public interface ILocationService
    {
        Task<IEnumerable<Location>> GetAll(string companyId);
        Task<Location> Get(string companyId, int locationId);
        Task<Location> Add(Location location);
        Task<Location> Update(Location location);
        Task<bool> Delete(string companyId, int locationId);
        /// <summary>Live "who's on site" roster per active location, for the Active Sites dashboard.</summary>
        Task<List<ActiveSiteStatusDto>> GetActiveSiteStatusAsync(string companyId);
        /// <summary>Gives the site a new tag key (the old tag link stops working) and clears NfcLastTappedAt.</summary>
        Task<Location?> RegenerateNfcTagAsync(string companyId, int locationId);
        /// <summary>The site's tag key, made only if it has none: a tag already on the wall keeps working.</summary>
        Task<Location?> EnsureNfcTagAsync(string companyId, int locationId);
        /// <summary>Active sites with their tag links, for the Mobile "Write tag" screen.</summary>
        Task<List<NfcTagLinkDto>> GetNfcTagLinksAsync(string companyId);
    }

    /// <summary>
    /// Service for managing locations.
    /// </summary>
    public class LocationService : ILocationService
    {
        private readonly ShiftWorkContext _context;
        private readonly ILogger<LocationService> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="LocationService"/> class.
        /// </summary>
        public LocationService(ShiftWorkContext context, ILogger<LocationService> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<IEnumerable<Location>> GetAll(string companyId)
        {
            return await _context.Locations.Where(l => l.CompanyId == companyId).OrderBy(l => l.LocationId).ToListAsync();
        }

        public async Task<Location> Get(string companyId, int locationId)
        {
            return await _context.Locations.FirstOrDefaultAsync(l => l.CompanyId == companyId && l.LocationId == locationId);
        }

        public Task<Location> Add(Location location) => _context.OneAtATimeAsync("locations", location.CompanyId, async () =>
        {
            EnsureRadius(location.RatioMax);
            EnsureTimeZone(location.TimeZone);
            if (location.Status == "Active") await EnsureNameAsync(location.CompanyId, location.Name, location.LocationId);

            location.NfcTagKey = location.RequireNfc ? NfcTagKeys.NewKey() : null;
            location.NfcLastTappedAt = null;
            _context.Locations.Add(location);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Location with ID {LocationId} created.", location.LocationId);
            return location;
        });

        private static void EnsureRadius(int meters)
        {
            if (meters is < 30 or > 5000) throw new RecordRefusedException("location_radius_invalid");
        }

        private static void EnsureTimeZone(string? zone)
        {
            if (!string.IsNullOrEmpty(zone) && !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
                throw new RecordRefusedException("location_timezone_invalid");
        }

        private async Task EnsureNameAsync(string companyId, string? name, int self)
        {
            var wanted = (name ?? string.Empty).Trim().ToLower();
            if (await _context.Locations.AnyAsync(l => l.CompanyId == companyId && l.LocationId != self && l.Status == "Active" && l.Name.Trim().ToLower() == wanted))
                throw new RecordRefusedException("location_name_taken", conflict: true);
        }

        public Task<Location> Update(Location location) => _context.OneAtATimeAsync("locations", location.CompanyId, () => SaveChangesToAsync(location));

        private async Task<Location> SaveChangesToAsync(Location location)
        {
            // Load existing entity from database to enable change tracking
            var existingLocation = await _context.Locations
                .FirstOrDefaultAsync(l => l.LocationId == location.LocationId && l.CompanyId == location.CompanyId);

            if (existingLocation == null)
            {
                throw new InvalidOperationException($"Location with ID {location.LocationId} not found.");
            }

            // Only what changes is checked: sites saved before these rules can still be edited.
            if (location.RatioMax != existingLocation.RatioMax) EnsureRadius(location.RatioMax);
            if (location.TimeZone != existingLocation.TimeZone) EnsureTimeZone(location.TimeZone);
            var renamed = !string.Equals(location.Name?.Trim(), existingLocation.Name?.Trim(), StringComparison.OrdinalIgnoreCase);
            if (location.Status == "Active" && (renamed || existingLocation.Status != "Active"))
                await EnsureNameAsync(location.CompanyId, location.Name, location.LocationId);

            // Update properties individually so EF Core can track which fields changed
            existingLocation.Name = location.Name;
            existingLocation.Address = location.Address;
            existingLocation.City = location.City;
            existingLocation.State = location.State;
            existingLocation.Region = location.Region;
            existingLocation.Street = location.Street;
            existingLocation.Building = location.Building;
            existingLocation.Floor = location.Floor;
            existingLocation.Department = location.Department;
            existingLocation.Country = location.Country;
            existingLocation.ZipCode = location.ZipCode;
            existingLocation.GeoCoordinates = location.GeoCoordinates;
            existingLocation.RatioMax = location.RatioMax;
            existingLocation.PhoneNumber = location.PhoneNumber;
            existingLocation.Email = location.Email;
            existingLocation.ExternalCode = location.ExternalCode;
            existingLocation.TimeZone = location.TimeZone;
            // The site form does not carry the settings; a save from it must not drop them.
            existingLocation.Settings = location.Settings ?? existingLocation.Settings;
            existingLocation.Status = location.Status;
            existingLocation.RequirePin = location.RequirePin;
            existingLocation.RequirePhoto = location.RequirePhoto;
            existingLocation.RequireNfc = location.RequireNfc;
            // NfcTagKey/NfcLastTappedAt are never copied from the caller. Turning the rule off keeps
            // the key so a tag already on the wall keeps working at an optional site.
            if (existingLocation.RequireNfc && string.IsNullOrEmpty(existingLocation.NfcTagKey))
            {
                existingLocation.NfcTagKey = NfcTagKeys.NewKey();
            }

            // SaveChangesAsync will trigger the audit interceptor with proper change tracking
            await _context.SaveChangesAsync();
            _logger.LogInformation("Location with ID {LocationId} updated.", location.LocationId);
            return existingLocation;
        }

        public async Task<bool> Delete(string companyId, int locationId)
        {
            var location = await _context.Locations.FirstOrDefaultAsync(l => l.CompanyId == companyId && l.LocationId == locationId);
            if (location == null)
            {
                return false;
            }

            // Also remove associated ScheduleShifts to prevent integrity errors
            var scheduleShifts = _context.ScheduleShifts.Where(ss => ss.LocationId == locationId);
            if (await scheduleShifts.AnyAsync())
            {
                _context.ScheduleShifts.RemoveRange(scheduleShifts);
            }

            _context.Locations.Remove(location);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Location with ID {LocationId} for company {CompanyId} deleted.", locationId, companyId);
            return true;
        }

        public async Task<Location?> RegenerateNfcTagAsync(string companyId, int locationId)
        {
            var location = await _context.Locations
                .FirstOrDefaultAsync(l => l.CompanyId == companyId && l.LocationId == locationId);
            if (location == null)
            {
                return null;
            }

            location.NfcTagKey = NfcTagKeys.NewKey();
            location.NfcLastTappedAt = null;
            await _context.SaveChangesAsync();
            _logger.LogInformation("NFC tag key regenerated for location {LocationId}.", locationId);
            return location;
        }

        public Task<Location?> EnsureNfcTagAsync(string companyId, int locationId) => _context.OneAtATimeAsync("locations", companyId, async () =>
        {
            var location = await _context.Locations.FirstOrDefaultAsync(l => l.CompanyId == companyId && l.LocationId == locationId);
            if (location != null && string.IsNullOrEmpty(location.NfcTagKey))
            {
                location.NfcTagKey = NfcTagKeys.NewKey();
                await _context.SaveChangesAsync();
            }
            return location;
        });

        public async Task<List<NfcTagLinkDto>> GetNfcTagLinksAsync(string companyId)
        {
            return await _context.Locations
                .AsNoTracking()
                .Where(l => l.CompanyId == companyId && l.Status == "Active")
                .OrderBy(l => l.Name)
                .Select(l => new NfcTagLinkDto
                {
                    LocationId = l.LocationId,
                    Name = l.Name,
                    RequireNfc = l.RequireNfc,
                    TagUrl = l.NfcTagKey == null ? null : NfcTagKeys.TagUrlBase + l.NfcTagKey,
                    NfcLastTappedAt = l.NfcLastTappedAt,
                })
                .ToListAsync();
        }

        public async Task<List<ActiveSiteStatusDto>> GetActiveSiteStatusAsync(string companyId)
        {
            var locations = await _context.Locations
                .Where(l => l.CompanyId == companyId && l.Status == "Active")
                .ToListAsync();

            var sitesByLocationId = locations.ToDictionary(l => l.LocationId, l => new ActiveSiteStatusDto
            {
                LocationId = l.LocationId,
                Name = l.Name,
                Address = l.Address,
            });
            const int unassignedLocationId = -1;

            var onShiftPersons = await _context.Persons
                .Where(p => p.CompanyId == companyId
                    && p.StatusShiftWork != null
                    && p.StatusShiftWork.StartsWith("OnShift"))
                .ToListAsync();

            var roleNames = await _context.Roles
                .Where(r => r.CompanyId == companyId)
                .ToDictionaryAsync(r => r.RoleId, r => r.Name);

            foreach (var person in onShiftPersons)
            {
                var lastClockIn = await _context.ShiftEvents
                    .Where(e => e.CompanyId == companyId && e.PersonId == person.PersonId && e.EventType == "clockin")
                    .OrderByDescending(e => e.EventDate)
                    .FirstOrDefaultAsync();

                if (lastClockIn == null)
                {
                    continue;
                }

                var timingStatus = "NoSchedule";
                var statusParts = person.StatusShiftWork?.Split(':');
                if (statusParts != null && statusParts.Length == 2)
                {
                    timingStatus = statusParts[1];
                }

                // Person.RoleId is obsolete for permission resolution (use UserRole instead) but is
                // still the field that holds an employee's job-title role — same field the People
                // list already displays it from.
#pragma warning disable CS0618
                string? roleName = person.RoleId.HasValue && roleNames.TryGetValue(person.RoleId.Value, out var rn)
                    ? rn
                    : null;
#pragma warning restore CS0618

                var entry = new ActiveSiteRosterEntryDto
                {
                    PersonId = person.PersonId,
                    Name = person.Name,
                    PhotoUrl = person.PhotoUrl,
                    RoleName = roleName,
                    ClockInTime = lastClockIn.EventDate,
                    TimingStatus = timingStatus,
                    GeofenceStatus = lastClockIn.GeofenceStatus ?? "Unknown",
                    GeofenceDistanceMeters = lastClockIn.GeofenceDistanceMeters,
                    GeofenceReviewed = lastClockIn.GeofenceReviewedAt.HasValue,
                    ShiftEventId = lastClockIn.EventLogId,
                };

                var targetLocationId = lastClockIn.LocationId.HasValue && sitesByLocationId.ContainsKey(lastClockIn.LocationId.Value)
                    ? lastClockIn.LocationId.Value
                    : unassignedLocationId;

                // Pre-migration events (no LocationId yet) or a since-archived location fall into "Unassigned".
                if (!sitesByLocationId.TryGetValue(targetLocationId, out var site))
                {
                    site = new ActiveSiteStatusDto { LocationId = unassignedLocationId, Name = "Unassigned", Address = "" };
                    sitesByLocationId[unassignedLocationId] = site;
                }
                site.Roster.Add(entry);
            }

            foreach (var site in sitesByLocationId.Values)
            {
                site.OnShiftCount = site.Roster.Count;
            }

            return sitesByLocationId.Values
                .OrderBy(s => s.LocationId == unassignedLocationId ? int.MaxValue : s.LocationId)
                .ToList();
        }
    }
}