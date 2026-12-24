using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public class LastAdminException : Exception
    {
        public LastAdminException() : base("This is the only administrator who can sign in. Give somebody else the Admin role first.") { }

        public object ToResponseBody() => new { code = "last_admin", message = Message };
    }

    /// <summary>A company is never left without an administrator who can sign in: nobody could get it back.</summary>
    public static class LastAdmin
    {
        /// <summary>Call before saving. Refuses when every such administrator is among those about to be lost.</summary>
        public static async Task KeepOneAsync(ShiftWorkContext db, string companyId, Func<CompanyUser, bool> lost)
        {
            var admins = await UsableAsync(db, companyId);
            if (admins.Count > 0 && admins.All(lost)) throw new LastAdminException();
        }

        /// <summary>The same, when an employee record is about to be deactivated or deleted.</summary>
        public static async Task KeepOneWithoutAsync(ShiftWorkContext db, Person person)
        {
            var links = await db.CompanyUserProfiles.AsNoTracking().Where(p => p.CompanyId == person.CompanyId)
                .Select(p => new { p.CompanyUserId, p.PersonId }).ToListAsync();
            var accounts = await db.Persons.Where(p => p.CompanyId == person.CompanyId && p.AccountId != null)
                .Select(p => p.AccountId).ToListAsync();

            // By account or link. The email counts only for a user tied to no employee record at all.
            await KeepOneAsync(db, person.CompanyId, user =>
            {
                var own = links.Where(l => l.CompanyUserId == user.CompanyUserId && l.PersonId != null).ToList();
                if (user.AccountId != null && user.AccountId == person.AccountId) return true;
                if (own.Any(l => l.PersonId == person.PersonId)) return true;
                return own.Count == 0 && !(user.AccountId != null && accounts.Contains(user.AccountId))
                    && string.Equals(user.Email, person.Email, StringComparison.OrdinalIgnoreCase);
            });
        }

        /// <summary>
        /// The roles of an invitation replace the ones held, except Admin, which accepting it never takes away.
        /// The caller saves.
        /// </summary>
        public static async Task ApplyInvitedRolesAsync(ShiftWorkContext db, string companyUserId, string companyId, IReadOnlyCollection<int> roleIds)
        {
            var held = await db.UserRoles.Include(r => r.Role)
                .Where(r => r.CompanyUserId == companyUserId && r.CompanyId == companyId).ToListAsync();
            db.UserRoles.RemoveRange(held.Where(r => !roleIds.Contains(r.RoleId) && r.Role.Name != RoleSeedService.AdminRoleName));
            db.UserRoles.AddRange(roleIds.Distinct().Where(id => held.All(r => r.RoleId != id))
                .Select(id => new UserRole { CompanyUserId = companyUserId, CompanyId = companyId, RoleId = id }));
        }

        // Somebody only added or invited has never signed in, and an inactive employee can't.
        private static Task<List<CompanyUser>> UsableAsync(ShiftWorkContext db, string companyId) =>
            db.CompanyUsers.AsNoTracking().Where(u => u.CompanyId == companyId && u.IsActive
                    && !u.Uid.StartsWith(InviteToken.Prefix) && !u.Uid.StartsWith("temp_")
                    && db.UserRoles.Any(r => r.CompanyUserId == u.CompanyUserId && r.CompanyId == companyId && r.Role.Name == RoleSeedService.AdminRoleName)
                    && !db.Persons.Any(p => p.CompanyId == companyId && u.AccountId != null && p.AccountId == u.AccountId && p.Status == "Inactive"))
                .ToListAsync();
    }
}
