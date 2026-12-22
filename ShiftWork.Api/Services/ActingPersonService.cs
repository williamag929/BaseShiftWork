using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// Who is making the request. A web admin may exist only as a CompanyUser, and a phone user
    /// may have no CompanyUser, so either side can be null.
    /// </summary>
    public record ActingPerson(int? PersonId, string? CompanyUserId)
    {
        public bool IsKnown => PersonId.HasValue || CompanyUserId != null;
    }

    public interface IActingPersonService
    {
        Task<ActingPerson> ResolveAsync(ClaimsPrincipal user, string companyId);
    }

    public class ActingPersonService : IActingPersonService
    {
        private readonly ShiftWorkContext _context;
        public ActingPersonService(ShiftWorkContext context) => _context = context;

        public async Task<ActingPerson> ResolveAsync(ClaimsPrincipal user, string companyId)
        {
            var email = (user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("email"))?.Trim().ToLowerInvariant();
            return new ActingPerson(
                await FindPersonAsync(user, companyId, email),
                await FindCompanyUserAsync(user, companyId, email));
        }

        private async Task<int?> FindPersonAsync(ClaimsPrincipal user, string companyId, string? email)
        {
            if (int.TryParse(user.FindFirstValue("personId"), out var claimed) &&
                await _context.Persons.AnyAsync(p => p.PersonId == claimed && p.CompanyId == companyId))
            {
                return claimed;
            }
            if (string.IsNullOrEmpty(email)) return null;

            return await _context.Persons
                .Where(p => p.CompanyId == companyId && p.Email != null && p.Email.ToLower() == email)
                .OrderBy(p => p.Status == "Active" ? 0 : 1).ThenBy(p => p.PersonId)
                .Select(p => (int?)p.PersonId)
                .FirstOrDefaultAsync();
        }

        private async Task<string?> FindCompanyUserAsync(ClaimsPrincipal user, string companyId, string? email)
        {
            var uid = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("user_id") ?? user.FindFirstValue("sub");
            if (!string.IsNullOrEmpty(uid))
            {
                var byUid = await _context.CompanyUsers
                    .Where(u => u.CompanyId == companyId && u.Uid == uid)
                    .Select(u => u.CompanyUserId)
                    .FirstOrDefaultAsync();
                if (byUid != null) return byUid;
            }
            if (string.IsNullOrEmpty(email)) return null;

            return await _context.CompanyUsers
                .Where(u => u.CompanyId == companyId && u.Email != null && u.Email.ToLower() == email)
                .Select(u => u.CompanyUserId)
                .FirstOrDefaultAsync();
        }
    }
}
