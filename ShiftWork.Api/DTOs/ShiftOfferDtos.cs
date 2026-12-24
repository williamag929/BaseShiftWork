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

    /// <param name="Answer">waiting, accepted, declined, asked (needs the manager), changed (the shift did) or closed.</param>
    public sealed record ShiftOfferAnswerDto(int PersonId, string Name, string Answer);

    public sealed record ShiftOffersDto(int? RequestId, string? Status, IReadOnlyList<ShiftOfferAnswerDto> Offers);
}
