using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;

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
        // The screens that approve start by reading the hours.
        private const string ReadPermission = "schedule-shift-summaries.read";

        private readonly ShiftWorkContext _context;

        public OwnHoursService(ShiftWorkContext context) => _context = context;

        public async Task<OwnHours> ForAsync(string companyId, ActingPerson actor)
        {
            var login = actor.CompanyUserId == null ? null : await _context.CompanyUsers.AsNoTracking()
                .Where(u => u.CompanyId == companyId && u.CompanyUserId == actor.CompanyUserId)
                .Select(u => new { u.Email, u.AccountId })
                .FirstOrDefaultAsync();
            var persons = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId)
                .Select(p => new { p.PersonId, p.Email, p.AccountId, p.Status })
                .ToListAsync();
            var links = (await _context.CompanyUserProfiles.AsNoTracking()
                    .Where(p => p.CompanyId == companyId && p.PersonId != null)
                    .Select(p => new { p.CompanyUserId, PersonId = p.PersonId!.Value })
                    .ToListAsync())
                .ToLookup(p => p.CompanyUserId, p => p.PersonId);

            // One human can be reached by more than one record. An email only speaks for a login that nothing else ties
            // to a person: two people can share one.
            HashSet<int> PeopleOf(string? companyUserId, Guid? account, string? email, int? claimed)
            {
                var linked = companyUserId == null ? Enumerable.Empty<int>() : links[companyUserId];
                var found = persons.Where(p => p.PersonId == claimed || linked.Contains(p.PersonId) || (account != null && p.AccountId == account))
                    .Select(p => p.PersonId).ToHashSet();
                if (found.Count == 0 && Clean(email) is { } address)
                    found = persons.Where(p => Clean(p.Email) == address).Select(p => p.PersonId).ToHashSet();
                return found;
            }

            var people = PeopleOf(actor.CompanyUserId, login?.AccountId, login?.Email, actor.PersonId);
            if (people.Count == 0) return new OwnHours(people, false);

            var accounts = persons.Where(p => people.Contains(p.PersonId)).Select(p => p.AccountId).Append(login?.AccountId)
                .Where(a => a != null).ToHashSet();
            var ownEmail = Clean(login?.Email);
            var inactive = persons.Where(p => p.AccountId != null && p.Status == "Inactive").Select(p => p.AccountId).ToHashSet();

            // The same chain the permission check follows. A uid that only marks an invitation belongs to nobody yet.
            var granted = await (
                    from role in _context.UserRoles.AsNoTracking()
                    join user in _context.CompanyUsers.AsNoTracking() on role.CompanyUserId equals user.CompanyUserId
                    join permission in _context.RolePermissions.AsNoTracking() on role.RoleId equals permission.RoleId
                    where role.CompanyId == companyId && user.CompanyId == companyId && user.IsActive
                        && !user.Uid.StartsWith(InviteToken.Prefix) && !user.Uid.StartsWith("temp_")
                        && (permission.Permission.Key == ApprovePermission || permission.Permission.Key == ReadPermission)
                    select new { user.CompanyUserId, user.Email, user.AccountId, permission.Permission.Key })
                .ToListAsync();

            var somebodyElse = granted.GroupBy(g => new { g.CompanyUserId, g.Email, g.AccountId })
                .Where(g => g.Select(x => x.Key).Distinct().Count() == 2)
                .Select(g => g.Key)
                .Any(a =>
                {
                    if (a.CompanyUserId == actor.CompanyUserId || (a.AccountId != null && (accounts.Contains(a.AccountId) || inactive.Contains(a.AccountId))))
                        return false;
                    var theirs = PeopleOf(a.CompanyUserId, a.AccountId, a.Email, null);
                    return theirs.Count > 0 ? !theirs.Overlaps(people) : ownEmail == null || Clean(a.Email) != ownEmail;
                });

            return new OwnHours(people, somebodyElse);
        }

        private static string? Clean(string? email) => string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
    }
}
