using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Authorization
{
    /// <summary>The member a session is, for permissions and for the sites it may see: the two have to agree.</summary>
    public static class CompanyMember
    {
        public static async Task<CompanyUser?> FindAsync(ShiftWorkContext db, ClaimsPrincipal user, string companyId)
        {
            var uid = UserClaims.GetUserId(user);
            if (string.IsNullOrWhiteSpace(uid)) return null;

            var member = await db.CompanyUsers.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Uid == uid && u.CompanyId == companyId);

            // API JWT tokens use personId as NameIdentifier, not CompanyUser.Uid.
            // Match by email so invite-accepted users can pass authorization.
            if (member == null && UserClaims.EmailFor(user, companyId) is { } email && !string.IsNullOrWhiteSpace(email))
            {
                member = await db.CompanyUsers.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Email == email && u.CompanyId == companyId);
            }
            return member;
        }
    }
}
