using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>Someone changed the clock times of a person's day: who, when, why, and the times before and after.</summary>
    public class PunchCorrection
    {
        [Key]
        public Guid PunchCorrectionId { get; set; }

        [Required, MaxLength(450)]
        public string CompanyId { get; set; } = string.Empty;
        public int PersonId { get; set; }
        public DateOnly Day { get; set; }

        [Required, MaxLength(500)]
        public string Reason { get; set; } = string.Empty;
        public string Before { get; set; } = string.Empty;
        public string After { get; set; } = string.Empty;

        public int? CorrectedByPersonId { get; set; }
        [MaxLength(450)]
        public string? CorrectedByCompanyUserId { get; set; }
        /// <summary>Kept as it was that day, so the record still reads well when the account is gone.</summary>
        [MaxLength(200)]
        public string CorrectedByName { get; set; } = string.Empty;
        public DateTime CorrectedAt { get; set; }
    }
}
