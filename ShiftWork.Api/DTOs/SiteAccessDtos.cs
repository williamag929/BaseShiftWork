using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.DTOs
{
    /// <param name="AskNames">Who can give a limited member sites, or all of them.</param>
    public record MySitesDto(bool Limited, IReadOnlyList<int> SiteIds, IReadOnlyList<string> AskNames);

    /// <param name="SuggestedSiteIds">Where the member has shifts and punches: a proposal, nothing is saved.</param>
    public record SiteAccessDto(string Uid, string Name, string Email, IReadOnlyList<string> Roles, bool Limited,
        IReadOnlyList<int> SiteIds, IReadOnlyList<int> SuggestedSiteIds);

    public record SiteAccessUpdateDto([Required] List<int> SiteIds);
}
