using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>One person asked to take the shift of a replacement request, and what they said.</summary>
    public class ShiftOffer
    {
        public const string Accepted = "Accepted";
        public const string Declined = "Declined";
        /// <summary>They said yes, and a rule warning leaves it to a manager.</summary>
        public const string Asked = "Asked";

        [Key]
        public int ShiftOfferId { get; set; }
        public string CompanyId { get; set; } = "";
        public int RequestId { get; set; }
        public int PersonId { get; set; }
        public DateTime OfferedAt { get; set; }
        public int? OfferedByPersonId { get; set; }
        public string? OfferedByCompanyUserId { get; set; }
        public string? Answer { get; set; }
        public DateTime? AnsweredAt { get; set; }

        // The shift as it was offered: if it is no longer that, the offer is over.
        public string Holder { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int? LocationId { get; set; }
    }
}
