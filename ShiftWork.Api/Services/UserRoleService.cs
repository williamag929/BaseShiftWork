using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public record UserAccess(List<string> Roles, List<string> Permissions, string? Theme);

    public interface IUserRoleService
    {
        /// <summary>The roles and permissions the permission check gives this session, or null.</summary>
        Task<UserAccess?> GetAccessAsync(string companyId, ClaimsPrincipal user);
        /// <summary>Saves the web colors of the person in this session. False when they are not in the company.</summary>
        Task<bool> SetThemeAsync(string companyId, ClaimsPrincipal user, string theme);
        Task<List<Role>?> GetUserRolesAsync(string companyId, string uid);
        Task<List<string>?> GetUserPermissionsAsync(string companyId, string uid);
        Task<List<Role>?> UpdateUserRolesAsync(string companyId, string uid, IEnumerable<int> roleIds, string? userId = null, string? userName = null);
        Task<List<Role>?> BootstrapAdminAsync(string companyId, string uid, string? userId = null, string? userName = null);
    }

    public class UserRoleService : IUserRoleService
    {
        private readonly ShiftWorkContext _context;
        private readonly IAuditLogService _auditLogService;

        public UserRoleService(ShiftWorkContext context, IAuditLogService auditLogService)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _auditLogService = auditLogService ?? throw new ArgumentNullException(nameof(auditLogService));
        }

        public async Task<UserAccess?> GetAccessAsync(string companyId, ClaimsPrincipal user)
        {
            var member = await FindMemberAsync(_context.CompanyUsers.AsNoTracking(), companyId, user);
            if (member == null) return null;

            var roles = _context.UserRoles.Where(ur => ur.CompanyUserId == member.CompanyUserId && ur.CompanyId == companyId);
            return new UserAccess(
                await roles.Select(ur => ur.Role.Name).OrderBy(name => name).ToListAsync(),
                await _context.RolePermissions
                    .Where(rp => roles.Any(ur => ur.RoleId == rp.RoleId))
                    .Select(rp => rp.Permission.Key).Distinct().OrderBy(key => key).ToListAsync(),
                member.Theme);
        }

        public async Task<bool> SetThemeAsync(string companyId, ClaimsPrincipal user, string theme)
        {
            var member = await FindMemberAsync(_context.CompanyUsers, companyId, user);
            if (member == null) return false;
            member.Theme = theme;
            await _context.SaveChangesAsync();
            return true;
        }

        private static async Task<CompanyUser?> FindMemberAsync(IQueryable<CompanyUser> users, string companyId, ClaimsPrincipal user)
        {
            var uid = UserClaims.GetUserId(user);
            var email = UserClaims.EmailFor(user, companyId);
            var member = await users.FirstOrDefaultAsync(u => u.CompanyId == companyId && u.Uid == uid);
            if (member == null && email != null)
                member = await users.FirstOrDefaultAsync(u => u.CompanyId == companyId && u.Email == email);
            return member is { IsActive: true } ? member : null;
        }

        public async Task<List<Role>?> GetUserRolesAsync(string companyId, string uid)
        {
            var user = await _context.CompanyUsers.FirstOrDefaultAsync(u => u.Uid == uid && u.CompanyId == companyId);
            if (user == null)
            {
                return null;
            }

            return await _context.UserRoles
                .Where(ur => ur.CompanyUserId == user.CompanyUserId && ur.CompanyId == companyId)
                .Select(ur => ur.Role)
                .OrderBy(r => r.Name)
                .ToListAsync();
        }

        public async Task<List<string>?> GetUserPermissionsAsync(string companyId, string uid)
        {
            var user = await _context.CompanyUsers.FirstOrDefaultAsync(u => u.Uid == uid && u.CompanyId == companyId);
            if (user == null)
            {
                return null;
            }

            var roleIds = await _context.UserRoles
                .Where(ur => ur.CompanyUserId == user.CompanyUserId && ur.CompanyId == companyId)
                .Select(ur => ur.RoleId)
                .ToListAsync();

            if (roleIds.Count == 0)
            {
                return new List<string>();
            }

            return await _context.RolePermissions
                .Where(rp => roleIds.Contains(rp.RoleId))
                .Select(rp => rp.Permission.Key)
                .Distinct()
                .OrderBy(key => key)
                .ToListAsync();
        }

        public async Task<List<Role>?> UpdateUserRolesAsync(string companyId, string uid, IEnumerable<int> roleIds, string? userId = null, string? userName = null)
        {
            var user = await _context.CompanyUsers.FirstOrDefaultAsync(u => u.Uid == uid && u.CompanyId == companyId);
            if (user == null)
            {
                return null;
            }

            var roleIdList = roleIds?.Distinct().ToList() ?? new List<int>();
            var roles = await _context.Roles.Where(r => r.CompanyId == companyId && roleIdList.Contains(r.RoleId)).ToListAsync();

            if (roleIdList.Count != roles.Count)
            {
                var missing = roleIdList.Except(roles.Select(r => r.RoleId)).ToList();
                if (missing.Count > 0)
                {
                    throw new InvalidOperationException($"Unknown roles: {string.Join(", ", missing)}");
                }
            }

            if (roles.All(r => r.Name != RoleSeedService.AdminRoleName))
                await LastAdmin.KeepOneAsync(_context, companyId, u => u.CompanyUserId == user.CompanyUserId);

            var existing = await _context.UserRoles
                .Where(ur => ur.CompanyUserId == user.CompanyUserId && ur.CompanyId == companyId)
                .Include(ur => ur.Role)
                .ToListAsync();

            // Capture old role names for audit
            var oldRoleNames = existing.Select(ur => ur.Role.Name).ToList();
            var newRoleNames = roles.Select(r => r.Name).ToList();

            if (existing.Count > 0)
            {
                _context.UserRoles.RemoveRange(existing);
            }

            var newLinks = roles.Select(r => new UserRole
            {
                CompanyUserId = user.CompanyUserId,
                RoleId = r.RoleId,
                CompanyId = companyId
            });

            _context.UserRoles.AddRange(newLinks);
            await _context.SaveChangesAsync();

            // Log role assignment changes if userId provided
            if (!string.IsNullOrEmpty(userId))
            {
                await _auditLogService.LogUserRoleAssignmentAsync(companyId, userId, userName, uid, oldRoleNames, newRoleNames);
            }

            return roles.OrderBy(r => r.Name).ToList();
        }

        public async Task<List<Role>?> BootstrapAdminAsync(string companyId, string uid, string? userId = null, string? userName = null)
        {
            var user = await _context.CompanyUsers.FirstOrDefaultAsync(u => u.Uid == uid && u.CompanyId == companyId);
            if (user == null)
            {
                return null;
            }

            var hasAnyRoles = await _context.UserRoles.AnyAsync(ur => ur.CompanyId == companyId);
            if (hasAnyRoles)
            {
                throw new InvalidOperationException("Roles already exist for this company.");
            }

            var adminRole = await _context.Roles.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Name == "Admin");
            if (adminRole == null)
            {
                throw new InvalidOperationException("Admin role not found for this company.");
            }

            _context.UserRoles.Add(new UserRole
            {
                CompanyUserId = user.CompanyUserId,
                RoleId = adminRole.RoleId,
                CompanyId = companyId
            });

            await _context.SaveChangesAsync();

            // Log bootstrap admin role assignment if userId provided
            if (!string.IsNullOrEmpty(userId))
            {
                await _auditLogService.LogUserRoleAssignmentAsync(companyId, userId, userName, uid, new List<string>(), new List<string> { "Admin" });
            }

            return new List<Role> { adminRole };
        }
    }
}
