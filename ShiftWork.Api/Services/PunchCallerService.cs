using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    /// <summary>Who is punching inside a company, and whether they may write and correct other people's times.</summary>
    public record PunchCaller(int? PersonId, bool MayCorrect);

    public interface IPunchCallerService
    {
        Task<PunchCaller> ResolveAsync(ClaimsPrincipal user, string companyId);
    }

    public class PunchCallerService : IPunchCallerService
    {
        private readonly ShiftWorkContext _context;

        public PunchCallerService(ShiftWorkContext context) => _context = context;

        public async Task<PunchCaller> ResolveAsync(ClaimsPrincipal user, string companyId)
        {
            int? personId;
            string? companyUserId;
            if (UserClaims.AccountId(user) is { } accountId)
            {
                personId = await _context.Persons.Where(p => p.CompanyId == companyId && p.AccountId == accountId)
                    .Select(p => (int?)p.PersonId).FirstOrDefaultAsync();
                companyUserId = await _context.CompanyUsers.Where(u => u.CompanyId == companyId && u.AccountId == accountId)
                    .Select(u => u.CompanyUserId).FirstOrDefaultAsync();
            }
            else
            {
                (personId, companyUserId) = await new ActingPersonService(_context).ResolveAsync(user, companyId);
                // A member known only by uid is still the employee with the member's email.
                if (personId == null && companyUserId != null)
                {
                    personId = await _context.Persons
                        .Where(p => p.CompanyId == companyId && _context.CompanyUsers.Any(u =>
                            u.CompanyUserId == companyUserId && u.Email.ToLower() == p.Email.ToLower()))
                        .OrderBy(p => p.Status == "Active" ? 0 : 1).ThenBy(p => p.PersonId)
                        .Select(p => (int?)p.PersonId)
                        .FirstOrDefaultAsync();
                }
            }

            var mayCorrect = companyUserId != null && await _context.UserRoles
                .Where(r => r.CompanyUserId == companyUserId && r.CompanyId == companyId && r.CompanyUser.IsActive)
                .AnyAsync(r => _context.RolePermissions.Any(p => p.RoleId == r.RoleId && p.Permission.Key == "shift-events.update"));
            return new PunchCaller(personId, mayCorrect);
        }
    }
}
