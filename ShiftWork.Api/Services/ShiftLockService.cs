using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IShiftLockService
    {
        /// <summary>A shift that has ended or has punches is history: it is not given away, moved or removed.</summary>
        Task<bool> IsClosedAsync(string companyId, Schedule shift);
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

        public async Task<bool> IsClosedAsync(string companyId, Schedule shift)
        {
            if (string.Equals(shift.Status, "void", StringComparison.OrdinalIgnoreCase)) return false;

            var site = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId && l.LocationId == shift.LocationId).Select(l => l.TimeZone).FirstOrDefaultAsync();
            var zone = LineupTime.TryResolve(site, out var found) ? found : await _companyZone.GetAsync(companyId);
            var span = WorkSpan.Of(shift.StartDate, shift.EndDate);
            var end = LineupTime.WallToInstantUtc(span.End, zone);
            if (end <= _time.GetUtcNow().UtcDateTime) return true;

            if (!int.TryParse(shift.PersonId, out var personId) || personId <= 0) return false;
            var early = (await _settings.GetOrCreateSettings(companyId)).AllowEarlyClockIn;
            var from = LineupTime.WallToInstantUtc(span.Start, zone).AddMinutes(-Math.Max(early, EarliestPunchMinutes));
            return await _context.ShiftEvents.AsNoTracking().AnyAsync(e => e.CompanyId == companyId && e.PersonId == personId
                && e.EventType == PunchTypes.ClockIn && e.EventDate >= from && e.EventDate <= end);
        }
    }
}
