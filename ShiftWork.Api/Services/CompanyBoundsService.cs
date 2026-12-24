using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface ICompanyBoundsService
    {
        /// <summary>Whether this person and this site are the company's. Person 0 is a shift nobody has yet.</summary>
        Task<bool> HoldsAsync(string companyId, int personId, int locationId);

        /// <summary>Whether the area is one of this site of the company; no area is fine.</summary>
        Task<bool> HoldsAreaAsync(string companyId, int? areaId, int? locationId);

        /// <summary>Whether everything a part of a shift points at is the company's.</summary>
        Task<bool> HoldsPartAsync(string companyId, ScheduleShift part);
    }

    public class CompanyBoundsService : ICompanyBoundsService
    {
        private readonly ShiftWorkContext _context;

        public CompanyBoundsService(ShiftWorkContext context) => _context = context;

        public async Task<bool> HoldsAsync(string companyId, int personId, int locationId) =>
            (personId == 0 || await _context.Persons.AnyAsync(p => p.CompanyId == companyId && p.PersonId == personId))
            && await _context.Locations.AnyAsync(l => l.CompanyId == companyId && l.LocationId == locationId);

        public async Task<bool> HoldsAreaAsync(string companyId, int? areaId, int? locationId) =>
            areaId is null or 0
            || await _context.Areas.AnyAsync(a => a.CompanyId == companyId && a.AreaId == areaId && a.LocationId == locationId);

        public async Task<bool> HoldsPartAsync(string companyId, ScheduleShift part) =>
            await HoldsAsync(companyId, part.PersonId, part.LocationId)
            && await _context.Schedules.AnyAsync(s => s.CompanyId == companyId && s.ScheduleId == part.ScheduleId)
            && await _context.Areas.AnyAsync(a => a.CompanyId == companyId && a.AreaId == part.AreaId
                // Like a shift's: the area has to be the site's, unless the part was already saved that way.
                && (a.LocationId == part.LocationId || _context.ScheduleShifts.Any(s => s.CompanyId == companyId
                    && s.ScheduleShiftId == part.ScheduleShiftId && s.AreaId == part.AreaId && s.LocationId == part.LocationId)))
            && (part.TaskShiftId == null || await _context.TaskShifts.AnyAsync(t => t.CompanyId == companyId && t.TaskShiftId == part.TaskShiftId));
    }
}
