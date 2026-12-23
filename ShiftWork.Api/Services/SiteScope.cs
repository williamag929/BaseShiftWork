using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// What one request may see and change. A member is limited when no role of theirs holds
    /// <see cref="AllSites"/>; everybody else, and every caller that is not a member, is not.
    /// </summary>
    public sealed class SiteScope
    {
        public const string AllSites = "locations.all";

        public static readonly SiteScope Everything = new();

        public bool Limited { get; init; }
        public string? Uid { get; init; }
        public int? PersonId { get; init; }
        /// <summary>The sites assigned to the member.</summary>
        public IReadOnlySet<int> Sites { get; init; } = new HashSet<int>();
        /// <summary>Sites of the member's own shifts and punches: their names have to be readable.</summary>
        public IReadOnlySet<int> OwnSites { get; init; } = new HashSet<int>();
        /// <summary>The member, and whoever has a shift or a punch at an assigned site, lately or ahead.</summary>
        public IReadOnlySet<int> People { get; init; } = new HashSet<int>();

        public bool Sees(int? site) => !Limited || (site is { } id && Sites.Contains(id));
        public bool Reads(int? site) => Sees(site) || (site is { } id && OwnSites.Contains(id));
        /// <summary>Company-wide content (no site) is everybody's.</summary>
        public bool ReadsContent(int? site) => site == null || Reads(site);
        public bool IsOwn(int person) => PersonId == person;
        public bool SeesPerson(int person) => !Limited || People.Contains(person);
        public bool ReadsRecord(int? site, int person) => !Limited || IsOwn(person) || Sees(site);

        /// <summary>A write needs the site and, when somebody is named, that somebody.</summary>
        public bool Changes(int? site, int? person) => !Limited || (Sees(site) && (person is null or 0 || SeesPerson(person.Value)));
    }

    public static class SiteScopeHttp
    {
        private const string Item = "SiteScope";

        public static SiteScope SiteScope(this HttpContext? http) =>
            http != null && http.Items.TryGetValue(Item, out var scope) && scope is SiteScope found ? found : Services.SiteScope.Everything;

        public static void SetSiteScope(this HttpContext http, SiteScope scope) => http.Items[Item] = scope;
    }
}
