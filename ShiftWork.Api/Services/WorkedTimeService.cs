using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// A worked shift with the site and area it is counted at. WallStart is its first punch as local
    /// wall time, the same kind of value as a planned start.
    /// </summary>
    public record AttributedShift(WorkedShift Shift, int? LocationId, int? AreaId, DateTime WallStart);

    public interface IWorkedTimeService
    {
        /// <summary>Shifts whose local day is between from and to, both included.</summary>
        Task<IReadOnlyList<AttributedShift>> GetAsync(string companyId, DateOnly from, DateOnly to, int? personId = null, int? locationId = null);
    }

    public class WorkedTimeService : IWorkedTimeService
    {
        private const int DefaultOpenLimitHours = 12;

        private readonly ShiftWorkContext _context;
        private readonly ICompanySettingsService _settings;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;

        public WorkedTimeService(ShiftWorkContext context, ICompanySettingsService settings, ICompanyTimeZoneService companyZone, TimeProvider time)
        {
            _context = context;
            _settings = settings;
            _companyZone = companyZone;
            _time = time;
        }

        public async Task<IReadOnlyList<AttributedShift>> GetAsync(string companyId, DateOnly from, DateOnly to, int? personId = null, int? locationId = null)
        {
            var companyZone = await _companyZone.GetAsync(companyId);
            var zones = await LoadLocationZonesAsync(companyId, companyZone);
            var settings = await _settings.GetOrCreateSettings(companyId);
            var openLimit = TimeSpan.FromHours(settings.AutoClockOutAfter > 0 ? settings.AutoClockOutAfter : DefaultOpenLimitHours);

            TimeZoneInfo Zone(int? id) => id.HasValue && zones.TryGetValue(id.Value, out var zone) ? zone : companyZone;

            var punches = await LoadPunchesAsync(companyId, from, to, personId, zones.Keys.ToHashSet());
            var shifts = WorkedTimeCalculator
                .Calculate(punches, Zone, settings.AutoDeductBreakMinutes, openLimit, _time.GetUtcNow().UtcDateTime)
                .Where(s => s.Day >= from && s.Day <= to)
                .ToList();
            if (shifts.Count == 0) return Array.Empty<AttributedShift>();

            var planned = await LoadPlannedAsync(companyId, from, to, shifts.Select(s => s.PersonId).ToHashSet());
            return shifts
                .Select(s => Attribute(s, planned, Zone))
                .Where(a => locationId == null || a.LocationId == locationId)
                .ToList();
        }

        private async Task<Dictionary<int, TimeZoneInfo>> LoadLocationZonesAsync(string companyId, TimeZoneInfo companyZone)
        {
            var locations = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId)
                .Select(l => new { l.LocationId, l.TimeZone })
                .ToListAsync();
            return locations.ToDictionary(l => l.LocationId, l => LineupTime.TryResolve(l.TimeZone, out var zone) ? zone : companyZone);
        }

        private async Task<List<Punch>> LoadPunchesAsync(string companyId, DateOnly from, DateOnly to, int? personId, HashSet<int> companyLocations)
        {
            // Wider than the asked range so a shift on either edge has both of its punches in any time zone.
            var start = from.AddDays(-2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var end = to.AddDays(3).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

            var query = _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId
                    && e.EventDate >= start && e.EventDate < end
                    && PunchTypes.StoredVariants.Contains(e.EventType));
            if (personId.HasValue) query = query.Where(e => e.PersonId == personId.Value);

            var rows = await query
                .Select(e => new { e.EventLogId, e.PersonId, e.EventType, e.EventDate, e.LocationId, e.EventObject })
                .ToListAsync();

            return rows.Select(e =>
            {
                var extra = PunchDetails.Parse(e.EventObject);
                var site = e.LocationId ?? extra.LocationId;
                return new Punch(e.EventLogId, e.PersonId, e.EventType!, e.EventDate,
                    site.HasValue && companyLocations.Contains(site.Value) ? site : null, extra.AutoClockOut, extra.Manual) { BreakMinutes = extra.BreakMinutes };
            }).ToList();
        }

        private sealed record Planned(int PersonId, DateTime WallStart, int? LocationId, int? AreaId, bool FromSchedule);

        private async Task<ILookup<(int PersonId, DateOnly Day), Planned>> LoadPlannedAsync(string companyId, DateOnly from, DateOnly to, HashSet<int> people)
        {
            // Planned times are wall-clock digits, so the calendar day is read straight from the stored value.
            var (start, _) = LineupTime.WallDayWindow(from);
            var (_, end) = LineupTime.WallDayWindow(to);

            var schedules = await _context.Schedules.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.StartDate >= start && s.StartDate < end)
                .Select(s => new { s.PersonId, s.StartDate, s.LocationId, s.AreaId, s.Status })
                .ToListAsync();
            var scheduleShifts = await _context.ScheduleShifts.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.StartDate >= start && s.StartDate < end)
                .Select(s => new { s.PersonId, s.StartDate, s.LocationId, s.AreaId, s.Status })
                .ToListAsync();

            return schedules
                .Where(s => !IsVoid(s.Status))
                .Select(s => new Planned(int.TryParse(s.PersonId, out var id) ? id : 0, s.StartDate, Positive(s.LocationId), Positive(s.AreaId), true))
                .Concat(scheduleShifts
                    .Where(s => !IsVoid(s.Status))
                    .Select(s => new Planned(s.PersonId, s.StartDate, Positive(s.LocationId), Positive(s.AreaId), false)))
                .Where(p => people.Contains(p.PersonId))
                .ToLookup(p => (p.PersonId, DateOnly.FromDateTime(p.WallStart)));
        }

        private static AttributedShift Attribute(
            WorkedShift shift, ILookup<(int PersonId, DateOnly Day), Planned> planned, Func<int?, TimeZoneInfo> zone)
        {
            var wall = TimeZoneInfo.ConvertTimeFromUtc((shift.InUtc ?? shift.OutUtc)!.Value, zone(shift.LocationId));
            var candidates = planned[(shift.PersonId, shift.Day)]
                .OrderByDescending(p => p.FromSchedule)
                .ThenBy(p => Math.Abs((p.WallStart - wall).Ticks))
                .ToList();

            var locationId = shift.LocationId ?? candidates.FirstOrDefault(p => p.LocationId.HasValue)?.LocationId;
            var areaId = locationId == null ? null : candidates.FirstOrDefault(p => p.LocationId == locationId && p.AreaId.HasValue)?.AreaId;
            return new AttributedShift(shift, locationId, areaId, wall);
        }

        private static bool IsVoid(string? status) => string.Equals(status, "void", StringComparison.OrdinalIgnoreCase);

        private static int? Positive(int? id) => id > 0 ? id : null;

        private readonly record struct PunchDetails(int? LocationId, bool AutoClockOut, bool Manual, int? BreakMinutes)
        {
            public static PunchDetails Parse(string? json)
            {
                if (string.IsNullOrWhiteSpace(json)) return default;
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object) return default;

                    int? location = null, pause = null;
                    bool auto = false, manual = false;
                    foreach (var property in doc.RootElement.EnumerateObject())
                    {
                        switch (property.Name.ToLowerInvariant())
                        {
                            case "locationid": location = Positive(ReadInt(property.Value)); break;
                            case "breakminutes": pause = ReadInt(property.Value) is >= 0 and var minutes ? minutes : null; break;
                            case "autoclockout": auto = property.Value.ValueKind == JsonValueKind.True; break;
                            case "manualclockin":
                            case "manualclockout": manual |= property.Value.ValueKind == JsonValueKind.True; break;
                        }
                    }
                    return new PunchDetails(location, auto, manual, pause);
                }
                catch (JsonException)
                {
                    return default;
                }
            }

            private static int? ReadInt(JsonElement value) => value.ValueKind switch
            {
                JsonValueKind.Number when value.TryGetInt32(out var number) => number,
                JsonValueKind.String when int.TryParse(value.GetString(), out var number) => number,
                _ => null,
            };
        }
    }
}
