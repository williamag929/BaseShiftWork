using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface ISeatRuleService
    {
        Task<IReadOnlyList<SeatRuleDto>> GetAsync(string companyId);

        /// <summary>Null when the company has no such site.</summary>
        Task<SeatRuleDto?> SetAsync(string companyId, int locationId, bool fixedSeats);

        /// <summary>
        /// A published fixed seat whose person cannot come: it is given to somebody else, not moved, hidden or removed.
        /// A draft has not filled a seat yet.
        /// </summary>
        Task<bool> MustBeRefilledAsync(string companyId, Schedule shift);

        /// <summary>Whether this person cannot be the one in a fixed seat: away, inactive or nobody.</summary>
        Task<bool> CannotFillAsync(string companyId, Schedule shift);
    }

    public class SeatRuleService : ISeatRuleService
    {
        private const string Key = "fixedSeats";

        private readonly ShiftWorkContext _context;
        private readonly IPlannedShiftService _planned;

        public SeatRuleService(ShiftWorkContext context, IPlannedShiftService planned)
        {
            _context = context;
            _planned = planned;
        }

        public async Task<IReadOnlyList<SeatRuleDto>> GetAsync(string companyId)
        {
            var sites = await _context.Locations.AsNoTracking().Where(l => l.CompanyId == companyId)
                .OrderBy(l => l.LocationId).Select(l => new { l.LocationId, l.Settings }).ToListAsync();
            return sites.Select(s => new SeatRuleDto(s.LocationId, IsFixed(s.Settings))).ToList();
        }

        public async Task<SeatRuleDto?> SetAsync(string companyId, int locationId, bool fixedSeats)
        {
            var site = await _context.Locations.FirstOrDefaultAsync(l => l.CompanyId == companyId && l.LocationId == locationId);
            if (site == null) return null;

            var settings = Parse(site.Settings);
            settings[Key] = fixedSeats;
            site.Settings = settings.ToJsonString();
            await _context.SaveChangesAsync();
            return new SeatRuleDto(locationId, fixedSeats);
        }

        public async Task<bool> MustBeRefilledAsync(string companyId, Schedule shift) =>
            ShiftSnapshot.IsVisible(shift.Status) && int.TryParse(shift.PersonId, out var id) && id > 0 && await CannotFillAsync(companyId, shift);

        public async Task<bool> CannotFillAsync(string companyId, Schedule shift)
        {
            if (!int.TryParse(shift.PersonId, out var personId)) return false;
            var settings = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId && l.LocationId == shift.LocationId).Select(l => l.Settings).FirstOrDefaultAsync();
            if (!IsFixed(settings)) return false;

            var active = await _context.Persons.AsNoTracking()
                .AnyAsync(p => p.CompanyId == companyId && p.PersonId == personId && p.Status.ToLower() == "active");
            if (!active) return true;

            var span = WorkSpan.Of(shift.StartDate, shift.EndDate);
            var away = await _planned.AwayAsync(companyId, span.Start.Date, span.End.Date.AddDays(1));
            return away[personId].Any(w => w.Overlaps(span.Start, span.End));
        }

        private static bool IsFixed(string? settings) => Parse(settings)[Key] is JsonValue value && value.TryGetValue(out bool isFixed) && isFixed;

        private static JsonObject Parse(string? settings)
        {
            try
            {
                return JsonNode.Parse(string.IsNullOrWhiteSpace(settings) ? "{}" : settings) as JsonObject ?? new JsonObject();
            }
            catch (JsonException)
            {
                return new JsonObject();
            }
        }
    }
}
