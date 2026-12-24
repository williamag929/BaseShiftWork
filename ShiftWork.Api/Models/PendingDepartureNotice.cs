using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>A company whose administrators still have to be told that somebody left.</summary>
    public class PendingDepartureNotice
    {
        public long PendingDepartureNoticeId { get; set; }
        [MaxLength(450)]
        public string CompanyId { get; set; } = string.Empty;
        [MaxLength(450)]
        public string Name { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public int Attempts { get; set; }
        public DateTime NextAttemptAt { get; set; }
    }
}
