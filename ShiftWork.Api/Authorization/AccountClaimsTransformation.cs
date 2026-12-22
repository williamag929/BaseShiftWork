using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// Turns an account session into the member of the company in the route, linked by id and never by email.
    /// It adds the claims the controllers and permission checks already read, so they need no change.
    /// </summary>
    public class AccountClaimsTransformation : IClaimsTransformation
    {
        private const string MemberIdentity = "loqzen-member";

        private readonly ShiftWorkContext _context;
        private readonly IHttpContextAccessor _http;

        public AccountClaimsTransformation(ShiftWorkContext context, IHttpContextAccessor http)
        {
            _context = context;
            _http = http;
        }

        public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            if (UserClaims.AccountId(principal) is not { } accountId) return principal;
            if (principal.Identities.Any(i => i.AuthenticationType == MemberIdentity)) return principal;
            var companyId = _http.HttpContext is { } http ? RouteCompany.Of(http) : null;
            if (string.IsNullOrEmpty(companyId)) return principal;

            var user = await _context.CompanyUsers.AsNoTracking()
                .Where(u => u.CompanyId == companyId && u.AccountId == accountId)
                .Select(u => new
                {
                    u.Uid, u.Email, u.IsActive,
                    NeedsSecondStep = !_context.Users.Any(a => a.Id == accountId && a.TwoFactorEnabled) &&
                        _context.UserRoles.Any(r => r.CompanyUserId == u.CompanyUserId && r.CompanyId == companyId && r.Role.Name == RoleSeedService.AdminRoleName),
                })
                .FirstOrDefaultAsync();
            var person = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && p.AccountId == accountId)
                .Select(p => new { p.PersonId, p.Email, p.Status })
                .FirstOrDefaultAsync();
            if ((user == null && person == null) || user is { IsActive: false } || person?.Status == "Inactive") return principal;

            var member = new ClaimsIdentity(MemberIdentity);
            if (user is { NeedsSecondStep: true })
            {
                // Nothing else is added, so no permission passes by another way.
                member.AddClaim(new Claim(SecondStepRequired.Claim, "true"));
                return With(principal, member);
            }
            member.AddClaim(new Claim(ClaimTypes.NameIdentifier, user?.Uid ?? person!.PersonId.ToString()));
            member.AddClaim(new Claim(ClaimTypes.Name, user?.Email ?? person!.Email));
            if (person != null) member.AddClaim(new Claim("personId", person.PersonId.ToString()));

            return With(principal, member);
        }

        private static ClaimsPrincipal With(ClaimsPrincipal principal, ClaimsIdentity member)
        {
            var result = new ClaimsPrincipal(principal.Identities);
            result.AddIdentity(member);
            return result;
        }
    }
}
