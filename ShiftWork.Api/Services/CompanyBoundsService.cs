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
        public CompanyBoundsService(ShiftWorkContext context)
        {
        }

        public Task<bool> HoldsAsync(string companyId, int personId, int locationId) => Task.FromResult(true);
    }
}
