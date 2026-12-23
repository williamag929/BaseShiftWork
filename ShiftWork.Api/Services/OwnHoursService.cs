using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    /// <summary>Which days are the signed-in person's own, and whether somebody else could approve them.</summary>
    public record OwnHours(IReadOnlySet<int> People, bool SomebodyElseCanApprove)
    {
        public const string Another = "another";
        public const string Self = "self";

        /// <summary>Null for somebody else's day.</summary>
        public string? Approval(int personId) => !People.Contains(personId) ? null : SomebodyElseCanApprove ? Another : Self;
    }

    public interface IOwnHoursService
    {
        Task<OwnHours> ForAsync(string companyId, ActingPerson actor);
    }

    public class OwnHoursService : IOwnHoursService
    {
        public const string ApprovePermission = "shift-summary-approvals.update";

        private readonly ShiftWorkContext _context;

        public OwnHoursService(ShiftWorkContext context) => _context = context;

        public async Task<OwnHours> ForAsync(string companyId, ActingPerson actor)
        {
            var login = actor.CompanyUserId == null ? null : await _context.CompanyUsers.AsNoTracking()
                .Where(u => u.CompanyId == companyId && u.CompanyUserId == actor.CompanyUserId)
                .Select(u => new { u.Email, u.AccountId })
                .FirstOrDefaultAsync();
            var email = login?.Email?.ToLowerInvariant();
            var account = login?.AccountId;
            var linked = await _context.CompanyUserProfiles.AsNoTracking()
                .Where(p => p.CompanyId == companyId && p.CompanyUserId == actor.CompanyUserId && p.PersonId != null)
                .Select(p => p.PersonId!.Value)
                .ToListAsync();

            // One human can be reached by more than one record, so any of them makes the day theirs.
            var mine = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && (p.PersonId == actor.PersonId || linked.Contains(p.PersonId)
                    || (account != null && p.AccountId == account) || (email != null && p.Email != null && p.Email.ToLower() == email)))
                .Select(p => new { p.PersonId, p.Email, p.AccountId })
                .ToListAsync();
            var people = mine.Select(p => p.PersonId).ToHashSet();
            if (people.Count == 0) return new OwnHours(people, false);

            var emails = mine.Select(p => p.Email?.ToLowerInvariant()).Append(email).Where(e => !string.IsNullOrEmpty(e)).ToHashSet();
            var accounts = mine.Select(p => p.AccountId).Append(account).Where(a => a != null).ToHashSet();
            var logins = (await _context.CompanyUserProfiles.AsNoTracking()
                    .Where(p => p.CompanyId == companyId && p.PersonId != null && people.Contains(p.PersonId.Value))
                    .Select(p => p.CompanyUserId)
                    .ToListAsync())
                .Append(actor.CompanyUserId).ToHashSet();

            // The same chain the permission check follows.
            var approvers = await (
                    from role in _context.UserRoles.AsNoTracking()
                    join user in _context.CompanyUsers.AsNoTracking() on role.CompanyUserId equals user.CompanyUserId
                    where role.CompanyId == companyId && user.CompanyId == companyId && user.IsActive
                        && _context.RolePermissions.Any(rp => rp.RoleId == role.RoleId && rp.Permission.Key == ApprovePermission)
                    select new { user.CompanyUserId, user.Email, user.AccountId })
                .ToListAsync();

            return new OwnHours(people, approvers.Any(a => !logins.Contains(a.CompanyUserId)
                && !emails.Contains(a.Email?.ToLowerInvariant()) && !accounts.Contains(a.AccountId)));
        }
    }
}
