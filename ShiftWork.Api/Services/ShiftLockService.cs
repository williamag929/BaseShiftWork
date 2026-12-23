using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <summary>How much of a shift is already history.</summary>
    public enum ShiftRecord
    {
        /// <summary>A draft, or published and neither over nor punched.</summary>
        Open,
        /// <summary>Over, and its person never punched on it.</summary>
        Ended,
        /// <summary>Its person has punched on it, at its site.</summary>
        Punched,
    }

    public interface IShiftLockService
    {
        Task<ShiftRecord> RecordAsync(string companyId, Schedule shift);
    }

    public class ShiftLockService : IShiftLockService
    {
        // People clock in some time before the shift, also where the company allows no early punch.
        private const int EarliestPunchMinutes = 60;

        private readonly ShiftWorkContext _context;
        private readonly ICompanySettingsService _settings;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;

        public ShiftLockService(ShiftWorkContext context, ICompanySettingsService settings, ICompanyTimeZoneService companyZone, TimeProvider time)
        {
            _context = context;
            _settings = settings;
            _companyZone = companyZone;
            _time = time;
        }

        public async Task<ShiftRecord> RecordAsync(string companyId, Schedule shift)
        {
            // Nobody was ever told of a draft, so nothing that happened hangs on it.
            if (!ShiftSnapshot.IsVisible(shift.Status)) return ShiftRecord.Open;

            var site = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId && l.LocationId == shift.LocationId).Select(l => l.TimeZone).FirstOrDefaultAsync();
            var zone = LineupTime.TryResolve(site, out var found) ? found : await _companyZone.GetAsync(companyId);
            var span = WorkSpan.Of(shift.StartDate, shift.EndDate);
            var end = LineupTime.WallToInstantUtc(span.End, zone);

            if (int.TryParse(shift.PersonId, out var personId) && personId > 0)
            {
                var early = (await _settings.GetOrCreateSettings(companyId)).AllowEarlyClockIn;
                var from = LineupTime.WallToInstantUtc(span.Start, zone).AddMinutes(-Math.Max(early, EarliestPunchMinutes));
                // Punches a correction took out are gone from the table; what is here counts.
                var punches = await _context.ShiftEvents.AsNoTracking()
                    .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventDate >= from && e.EventDate <= end
                        && PunchTypes.StoredVariants.Contains(e.EventType))
                    .Select(e => new { e.EventType, e.LocationId, e.EventObject }).ToListAsync();
                if (punches.Any(p => PunchTypes.Normalize(p.EventType) == PunchTypes.ClockIn
                        && ((p.LocationId ?? PunchMarks.Read(p.EventObject).LocationId) is not { } at || at == shift.LocationId)))
                    return ShiftRecord.Punched;
            }

            return end <= _time.GetUtcNow().UtcDateTime ? ShiftRecord.Ended : ShiftRecord.Open;
        }
    }
}
