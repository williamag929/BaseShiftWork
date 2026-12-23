using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public enum SiteAccessResult { Saved, NoSuchMember, NoSuchSite }

    public interface ISiteAccessService
    {
        Task<SiteScope> ScopeAsync(string companyId, ClaimsPrincipal user);
        Task<MySitesDto> MineAsync(string companyId, SiteScope scope);
        Task<List<SiteAccessDto>> ListAsync(string companyId);
        Task<SiteAccessResult> ReplaceAsync(string companyId, string uid, IReadOnlyCollection<int> siteIds);
    }

    public class SiteAccessService : ISiteAccessService
    {
        // Long enough to correct last month's hours of somebody who has since moved on.
        internal static readonly TimeSpan Lately = TimeSpan.FromDays(90);

        private readonly ShiftWorkContext _db;
        private readonly IActingPersonService _acting;

        private readonly IMemoryCache? _cache;

        public SiteAccessService(ShiftWorkContext db, IActingPersonService acting, IMemoryCache? cache = null)
        {
            _cache = cache;
            _db = db;
            _acting = acting;
        }

        public async Task<SiteScope> ScopeAsync(string companyId, ClaimsPrincipal user)
        {
            var member = await CompanyMember.FindAsync(_db, user, companyId);
            if (member is not { IsActive: true }) return SiteScope.Everything;

            var key = ("site-scope", companyId, member.CompanyUserId, UserClaims.GetUserId(user), UserClaims.EmailFor(user, companyId));
            var version = SiteScopeCache.Version;
            if (_cache == null || !_cache.TryGetValue(key, out (long Version, SiteScope Scope) kept) || kept.Version != version)
            {
                kept = (version, await ReadScopeAsync(companyId, user, member));
                _cache?.Set(key, kept, SiteScopeCache.Kept);
            }

            var scope = kept.Scope;
            if (!scope.Limited || scope.PersonId is not { } me) return scope;
            // Their own sites are read each time: they have just clocked in somewhere new.
            return new SiteScope
            {
                Limited = true, Uid = scope.Uid, PersonId = me, Sites = scope.Sites, People = scope.People,
                OwnSites = await WorkedAtAsync(companyId, me, DateTime.UtcNow - Lately),
            };
        }

        private async Task<SiteScope> ReadScopeAsync(string companyId, ClaimsPrincipal user, CompanyUser member)
        {
            var roles = _db.UserRoles.Where(u => u.CompanyId == companyId && u.CompanyUserId == member.CompanyUserId).Select(u => u.RoleId);
            // Before the permission is seeded there is nothing anybody could be lacking.
            if (!await _db.Permissions.AnyAsync(p => p.Key == SiteScope.AllSites)
                || !await roles.AnyAsync()
                // Admin is given every permission again at each start, and it is who gives out the sites.
                || await _db.Roles.AnyAsync(r => r.CompanyId == companyId && r.Name == RoleSeedService.AdminRoleName && roles.Contains(r.RoleId))
                || await _db.RolePermissions.AnyAsync(r => roles.Contains(r.RoleId) && r.Permission.Key == SiteScope.AllSites))
            {
                return SiteScope.Everything;
            }

            var sites = (await _db.UserLocationScopes.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.CompanyUserId == member.CompanyUserId)
                .Select(s => s.LocationId).ToListAsync()).ToHashSet();
            var person = (await _acting.ResolveAsync(user, companyId)).PersonId;
            var since = DateTime.UtcNow - Lately;

            var people = new HashSet<int>(await PeopleAtAsync(_db, companyId, sites, since));
            if (person is { } own) people.Add(own);
            return new SiteScope { Limited = true, Uid = member.Uid, PersonId = person, Sites = sites, People = people };
        }

        internal static async Task<List<int>> PeopleAtAsync(ShiftWorkContext db, string companyId, HashSet<int> sites, DateTime since)
        {
            if (sites.Count == 0) return new List<int>();
            var ids = sites.ToList();

            var scheduled = await db.Schedules.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.Status != "void" && s.EndDate >= since && s.LocationId != null && ids.Contains(s.LocationId.Value))
                .Select(s => s.PersonId).Distinct().ToListAsync();
            var parts = await db.ScheduleShifts.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.Status != "void" && s.EndDate >= since && ids.Contains(s.LocationId))
                .Select(s => s.PersonId).Distinct().ToListAsync();
            var punched = await db.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.EventDate >= since && e.LocationId != null && ids.Contains(e.LocationId.Value))
                .Select(e => e.PersonId).Distinct().ToListAsync();

            return parts.Concat(punched)
                .Concat(scheduled.Select(p => int.TryParse(p, out var id) ? id : 0))
                .Where(id => id > 0).Distinct().ToList();
        }

        private async Task<HashSet<int>> WorkedAtAsync(string companyId, int person, DateTime since)
        {
            var text = person.ToString();
            var found = await _db.Schedules.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.PersonId == text && s.Status != "void" && s.LocationId != null)
                .Select(s => s.LocationId!.Value).Distinct().ToListAsync();
            found.AddRange(await _db.ScheduleShifts.AsNoTracking()
                .Where(s => s.CompanyId == companyId && s.PersonId == person && s.Status != "void")
                .Select(s => s.LocationId).Distinct().ToListAsync());
            found.AddRange(await _db.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.PersonId == person && e.EventDate >= since && e.LocationId != null)
                .Select(e => e.LocationId!.Value).Distinct().ToListAsync());
            return found.ToHashSet();
        }

        public async Task<MySitesDto> MineAsync(string companyId, SiteScope scope)
        {
            if (!scope.Limited) return new MySitesDto(false, Array.Empty<int>(), Array.Empty<string>());

            var holders = (
                from link in _db.UserRoles
                join grant in _db.RolePermissions on link.RoleId equals grant.RoleId
                where link.CompanyId == companyId
                select new { link.CompanyUserId, grant.Permission.Key });
            var fixers = await _db.CompanyUsers.AsNoTracking()
                .Where(m => m.CompanyId == companyId && m.IsActive
                    && holders.Any(h => h.CompanyUserId == m.CompanyUserId && h.Key == SiteScope.AllSites)
                    && holders.Any(h => h.CompanyUserId == m.CompanyUserId && h.Key == "company-users.roles.update"))
                .OrderBy(m => m.DisplayName).Select(m => m.DisplayName).Take(3).ToListAsync();

            return new MySitesDto(true, scope.Sites.Order().ToList(), fixers);
        }

        public async Task<List<SiteAccessDto>> ListAsync(string companyId)
        {
            var members = await _db.CompanyUsers.AsNoTracking()
                .Where(u => u.CompanyId == companyId && u.IsActive)
                .OrderBy(u => u.DisplayName).ToListAsync();
            var roles = await (
                from link in _db.UserRoles.AsNoTracking()
                join role in _db.Roles.AsNoTracking() on link.RoleId equals role.RoleId
                where link.CompanyId == companyId && role.CompanyId == companyId
                select new { link.CompanyUserId, role.RoleId, role.Name }).ToListAsync();
            var roleIds = roles.Select(r => r.RoleId).Distinct().ToList();
            var whole = (await _db.RolePermissions.AsNoTracking()
                .Where(r => roleIds.Contains(r.RoleId) && r.Permission.Key == SiteScope.AllSites)
                .Select(r => r.RoleId).ToListAsync()).ToHashSet();
            whole.UnionWith(roles.Where(r => r.Name == RoleSeedService.AdminRoleName).Select(r => r.RoleId));
            var assigned = (await _db.UserLocationScopes.AsNoTracking()
                    .Where(s => s.CompanyId == companyId).ToListAsync())
                .ToLookup(s => s.CompanyUserId, s => s.LocationId);
            var emails = members.Select(m => m.Email.ToLower()).ToList();
            var accounts = members.Where(m => m.AccountId != null).Select(m => m.AccountId).ToList();
            var links = (await _db.CompanyUserProfiles.AsNoTracking()
                    .Where(p => p.CompanyId == companyId && p.PersonId != null)
                    .Select(p => new { p.CompanyUserId, PersonId = p.PersonId!.Value }).ToListAsync())
                .ToLookup(p => p.CompanyUserId, p => p.PersonId);
            var persons = await _db.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId
                    && ((p.Email != null && emails.Contains(p.Email.ToLower())) || accounts.Contains(p.AccountId)))
                .Select(p => new { p.PersonId, p.Email, p.AccountId }).ToListAsync();
            var since = DateTime.UtcNow - Lately;

            var list = new List<SiteAccessDto>(members.Count);
            foreach (var member in members)
            {
                var mine = roles.Where(r => r.CompanyUserId == member.CompanyUserId).ToList();
                var limited = mine.Count > 0 && !mine.Any(r => whole.Contains(r.RoleId));
                var suggested = new HashSet<int>();
                if (limited)
                {
                    var theirs = persons.Where(p => (p.Email != null && p.Email.ToLower() == member.Email.ToLower())
                            || (member.AccountId != null && p.AccountId == member.AccountId))
                        .Select(p => p.PersonId).Concat(links[member.CompanyUserId]).Distinct();
                    foreach (var person in theirs) suggested.UnionWith(await WorkedAtAsync(companyId, person, since));
                }
                list.Add(new SiteAccessDto(member.Uid, member.DisplayName, member.Email, mine.Select(r => r.Name).Order().ToList(),
                    limited, assigned[member.CompanyUserId].Order().ToList(), suggested.Order().ToList()));
            }
            return list;
        }

        public async Task<SiteAccessResult> ReplaceAsync(string companyId, string uid, IReadOnlyCollection<int> siteIds)
        {
            var member = await _db.CompanyUsers.AsNoTracking().FirstOrDefaultAsync(u => u.CompanyId == companyId && u.Uid == uid);
            if (member == null) return SiteAccessResult.NoSuchMember;

            var wanted = siteIds.Distinct().ToList();
            var known = await _db.Locations.CountAsync(l => l.CompanyId == companyId && wanted.Contains(l.LocationId));
            if (known != wanted.Count) return SiteAccessResult.NoSuchSite;

            var stored = await _db.UserLocationScopes
                .Where(s => s.CompanyId == companyId && s.CompanyUserId == member.CompanyUserId).ToListAsync();
            _db.UserLocationScopes.RemoveRange(stored.Where(s => !wanted.Contains(s.LocationId)));
            _db.UserLocationScopes.AddRange(wanted.Where(id => stored.All(s => s.LocationId != id))
                .Select(id => new UserLocationScope { CompanyId = companyId, CompanyUserId = member.CompanyUserId, LocationId = id }));
            await _db.SaveChangesAsync();
            return SiteAccessResult.Saved;
        }
    }
}
