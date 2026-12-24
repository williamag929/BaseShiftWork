using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public interface IRolePermissionService
    {
        Task<List<Permission>?> GetRolePermissionsAsync(string companyId, int roleId);
        Task<Dictionary<int, List<string>>> GetPermissionKeysByRoleIdsAsync(IEnumerable<int> roleIds);
        /// <summary>
        /// The keys to save: a sender that does not know "all sites" keeps it on a role that has it, and gives it to a
        /// new one (no <paramref name="roleId"/>), as every role had before.
        /// </summary>
        Task<List<string>> KeepingAllSitesAsync(string companyId, int? roleId, IEnumerable<string> keys, bool knowsAllSites);

        /// <summary>A new role may answer the shifts offered to whoever holds it, unless a sender that knows of it left it out.</summary>
        Task<List<string>> AnsweringOffersAsync(List<string> keys, bool knowsShiftOffers);
        Task<List<Permission>?> UpdateRolePermissionsAsync(string companyId, int roleId, IEnumerable<string> permissionKeys, string? userId = null, string? userName = null);
    }

    public class RolePermissionService : IRolePermissionService
    {
        private readonly ShiftWorkContext _context;
        private readonly IPermissionService _permissionService;
        private readonly IAuditLogService _auditLogService;

        public RolePermissionService(ShiftWorkContext context, IPermissionService permissionService, IAuditLogService auditLogService)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _permissionService = permissionService ?? throw new ArgumentNullException(nameof(permissionService));
            _auditLogService = auditLogService ?? throw new ArgumentNullException(nameof(auditLogService));
        }

        public async Task<List<Permission>?> GetRolePermissionsAsync(string companyId, int roleId)
        {
            var role = await _context.Roles.FirstOrDefaultAsync(r => r.RoleId == roleId && r.CompanyId == companyId);
            if (role == null)
            {
                return null;
            }

            var permissions = await _context.RolePermissions
                .Where(rp => rp.RoleId == roleId)
                .Select(rp => rp.Permission)
                .OrderBy(p => p.Key)
                .ToListAsync();

            return permissions;
        }

        public async Task<Dictionary<int, List<string>>> GetPermissionKeysByRoleIdsAsync(IEnumerable<int> roleIds)
        {
            var roleIdList = roleIds.ToList();
            var rows = await _context.RolePermissions
                .Where(rp => roleIdList.Contains(rp.RoleId))
                .Select(rp => new { rp.RoleId, rp.Permission.Key })
                .ToListAsync();

            return rows
                .GroupBy(r => r.RoleId)
                .ToDictionary(g => g.Key, g => g.Select(r => r.Key).OrderBy(k => k).ToList());
        }

        public async Task<List<string>> KeepingAllSitesAsync(string companyId, int? roleId, IEnumerable<string> keys, bool knowsAllSites)
        {
            var wanted = keys?.ToList() ?? new List<string>();
            if (knowsAllSites || wanted.Contains(SiteScope.AllSites, StringComparer.OrdinalIgnoreCase)) return wanted;

            var keep = roleId is { } id
                ? await _context.RolePermissions.AnyAsync(r => r.RoleId == id && r.Role.CompanyId == companyId && r.Permission.Key == SiteScope.AllSites)
                : await _context.Permissions.AnyAsync(p => p.Key == SiteScope.AllSites);
            if (keep) wanted.Add(SiteScope.AllSites);
            return wanted;
        }

        public async Task<List<string>> AnsweringOffersAsync(List<string> keys, bool knowsShiftOffers)
        {
            if (!knowsShiftOffers && !keys.Contains(PermissionSeedService.AnswerShiftOffers, StringComparer.OrdinalIgnoreCase)
                && await _context.Permissions.AnyAsync(p => p.Key == PermissionSeedService.AnswerShiftOffers))
                keys.Add(PermissionSeedService.AnswerShiftOffers);
            return keys;
        }

        public async Task<List<Permission>?> UpdateRolePermissionsAsync(string companyId, int roleId, IEnumerable<string> permissionKeys, string? userId = null, string? userName = null)
        {
            var role = await _context.Roles.FirstOrDefaultAsync(r => r.RoleId == roleId && r.CompanyId == companyId);
            if (role == null)
            {
                return null;
            }

            var permissions = await _permissionService.GetByKeysAsync(companyId, permissionKeys);
            var requestedKeys = permissionKeys?.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).ToList() ?? new List<string>();

            if (requestedKeys.Count != permissions.Count)
            {
                var missing = requestedKeys.Except(permissions.Select(p => p.Key), StringComparer.OrdinalIgnoreCase).ToList();
                if (missing.Count > 0)
                {
                    throw new InvalidOperationException($"Unknown permissions: {string.Join(", ", missing)}");
                }
            }

            var existing = await _context.RolePermissions.Where(rp => rp.RoleId == roleId).Include(rp => rp.Permission).ToListAsync();
            var oldPermissionKeys = existing.Select(rp => rp.Permission.Key).ToList();

            if (existing.Count > 0)
            {
                _context.RolePermissions.RemoveRange(existing);
            }

            var newLinks = permissions.Select(p => new RolePermission
            {
                RoleId = roleId,
                PermissionId = p.PermissionId
            });

            _context.RolePermissions.AddRange(newLinks);
            await _context.SaveChangesAsync();

            // Log permission updates if userId provided
            if (!string.IsNullOrEmpty(userId))
            {
                await _auditLogService.LogRolePermissionUpdateAsync(companyId, userId, userName, roleId, role.Name, oldPermissionKeys, permissions.Select(p => p.Key).ToList());
            }

            return permissions.OrderBy(p => p.Key).ToList();
        }
    }
}
