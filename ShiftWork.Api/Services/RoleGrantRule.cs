using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    /// <summary>Nobody gives rights they don't have, or takes over the login of someone who has more.</summary>
    public interface IRoleGrantRule
    {
        Task<bool> CanGrantAsync(string companyId, ClaimsPrincipal actor, IReadOnlyCollection<int>? roleIds);
        Task<bool> CanRecoverAsync(string companyId, ClaimsPrincipal actor, string companyUserId);
        Task<bool> CanChangeEmailAsync(string companyId, ClaimsPrincipal actor, int personId, string? oldEmail, string? newEmail);
    }

    public class RoleGrantRule : IRoleGrantRule
    {
        private readonly ShiftWorkContext _context;
        private readonly IUserRoleService _userRoles;

        public RoleGrantRule(ShiftWorkContext context, IUserRoleService userRoles)
        {
            _context = context;
            _userRoles = userRoles;
        }

        public async Task<bool> CanGrantAsync(string companyId, ClaimsPrincipal actor, IReadOnlyCollection<int>? roleIds)
        {
            var wanted = roleIds?.Distinct().ToList() ?? new List<int>();
            if (wanted.Count == 0) return true;
            if (await _context.Roles.CountAsync(r => r.CompanyId == companyId && wanted.Contains(r.RoleId)) != wanted.Count) return false;

            var given = await _context.RolePermissions
                .Where(rp => wanted.Contains(rp.RoleId))
                .Select(rp => rp.Permission.Key)
                .Distinct()
                .ToListAsync();
            var own = await _userRoles.GetAccessAsync(companyId, actor);
            return own != null && !given.Except(own.Permissions).Any();
        }

        public async Task<bool> CanRecoverAsync(string companyId, ClaimsPrincipal actor, string companyUserId)
        {
            // A pending invitation has its roles only in the profiles.
            var roles = await _context.UserRoles
                .Where(ur => ur.CompanyId == companyId && ur.CompanyUserId == companyUserId)
                .Select(ur => ur.RoleId)
                .Union(_context.CompanyUserProfiles
                    .Where(p => p.CompanyId == companyId && p.CompanyUserId == companyUserId && p.IsActive)
                    .Select(p => p.RoleId))
                .ToListAsync();
            return await CanGrantAsync(companyId, actor, roles);
        }

        public async Task<bool> CanChangeEmailAsync(string companyId, ClaimsPrincipal actor, int personId, string? oldEmail, string? newEmail)
        {
            var before = oldEmail?.Trim().ToLowerInvariant() ?? string.Empty;
            var after = newEmail?.Trim().ToLowerInvariant() ?? string.Empty;
            if (before == after) return true;

            // Employees and logins are still matched by email, so both the login left behind and the one reached count.
            var logins = await _context.CompanyUsers
                .Where(u => u.CompanyId == companyId && (
                    (u.Email.ToLower() == before && before != "") || (u.Email.ToLower() == after && after != "") ||
                    _context.CompanyUserProfiles.Any(p => p.CompanyId == companyId && p.PersonId == personId && p.CompanyUserId == u.CompanyUserId && p.IsActive)))
                .Select(u => u.CompanyUserId)
                .ToListAsync();
            foreach (var login in logins)
            {
                if (!await CanRecoverAsync(companyId, actor, login)) return false;
            }
            return true;
        }
    }
}
