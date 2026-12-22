using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ShiftWork.Api.Models
{
    public class ShiftSummaryApproval
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string CompanyId { get; set; } = string.Empty;

        [Required]
        public int PersonId { get; set; }

        [Required]
        [Column(TypeName = "date")]
        public DateTime Day { get; set; }

        // Values: not_shifted, shifted, approved, avoid
        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "shifted";

        public int? ApprovedBy { get; set; }
        /// <summary>The web account that decided. Set even when that account has no Person.</summary>
        [MaxLength(450)]
        public string? ApprovedByCompanyUserId { get; set; }
        public DateTime? ApprovedAt { get; set; }

        /// <summary>
        /// The day's minutes, across all sites, at the moment of approval. If the punches change later
        /// the summary shows the day as waiting again. Null for approvals made before this existed.
        /// </summary>
        public int? ApprovedMinutes { get; set; }

        /// <summary>Hash of the approved shifts, so moving a shift to another hour or site also counts as a change.</summary>
        [MaxLength(64)]
        public string? ApprovedFingerprint { get; set; }
        public string? Notes { get; set; }
    }
}
