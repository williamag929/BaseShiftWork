using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    public interface ICompanyBoundsService
    {
        /// <summary>Whether this person and this site are the company's. Person 0 is a shift nobody has yet.</summary>
        Task<bool> HoldsAsync(string companyId, int personId, int locationId);
    }

    public class CompanyBoundsService : ICompanyBoundsService
    {
        private readonly ShiftWorkContext _context;

        public CompanyBoundsService(ShiftWorkContext context) => _context = context;

        public async Task<bool> HoldsAsync(string companyId, int personId, int locationId) =>
            (personId == 0 || await _context.Persons.AnyAsync(p => p.CompanyId == companyId && p.PersonId == personId))
            && await _context.Locations.AnyAsync(l => l.CompanyId == companyId && l.LocationId == locationId);
    }
}
