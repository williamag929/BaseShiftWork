using System;
using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    /// <summary>An offer the signed-in person can still answer. Times are wall-clock digits at the site.</summary>
    /// <param name="IsRest">The shift is being worked: what is offered starts now.</param>
    /// <param name="WeekHours">Hours of that week counting this shift.</param>
    /// <param name="Version">Sent back with the answer, so nothing else is accepted than what was shown.</param>
    public sealed record ShiftOfferDto(int OfferId, DateTime Start, DateTime End, string? LocationName, bool IsRest, decimal WeekHours, bool NeedsManager, string Version);

    public sealed class AnswerShiftOfferDto
    {
        public string Version { get; set; } = "";
    }

    /// <param name="Answer">
    /// waiting, accepted, declined, asked (needs the manager), changed (the shift did), closed, or cannot (their role does
    /// not let them answer).
    /// </param>
    /// <param name="Why">For "asked": the rules a manager has to set aside, as shift checks name them.</param>
    public sealed record ShiftOfferAnswerDto(int PersonId, string Name, string Answer, IReadOnlyList<ShiftConflictDto> Why);

    /// <summary>A yes that waits for a manager. Times are the wall clock of the site, of what would be given.</summary>
    public sealed record WaitingOfferDto(int ShiftId, int RequestId, int PersonId, string Name, DateTime Start, DateTime End, bool IsRest,
        string? LocationName, string? HolderName, IReadOnlyList<ShiftConflictDto> Why, string Version);

    /// <param name="IsRest">The shift is being worked: whoever is given it now gets what is left.</param>
    public sealed record ShiftOffersDto(int? RequestId, string? Status, IReadOnlyList<ShiftOfferAnswerDto> Offers, bool IsRest = false);

    /// <param name="Reason">"no_permission", or "no_app" when the notice found no phone to reach.</param>
    public sealed record CannotAnswerDto(int PersonId, string Name, string Reason);
}
