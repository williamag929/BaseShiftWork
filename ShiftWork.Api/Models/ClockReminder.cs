using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>A person was reminded once about a shift. The row is written before sending, so nobody is told twice.</summary>
    public class ClockReminder
    {
        public const string ClockIn = "in";
        public const string ClockOut = "out";

        [Key]
        public long ClockReminderId { get; set; }

        [Required, MaxLength(450)]
        public string CompanyId { get; set; } = string.Empty;
        public int PersonId { get; set; }

        [Required, MaxLength(10)]
        public string Kind { get; set; } = ClockIn;

        /// <summary>The planned start for a clock-in; the clock-in itself for a clock-out.</summary>
        public DateTime ShiftAt { get; set; }
        public DateTime SentAt { get; set; }
        /// <summary>False when the person has no phone registered or the push service refused it.</summary>
        public bool Delivered { get; set; }
    }
}
