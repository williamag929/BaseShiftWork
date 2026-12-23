using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>A tablet punch the server did not accept, kept so the office can see it. It never counts as worked time.</summary>
    public class KioskRefusedPunch
    {
        public int KioskRefusedPunchId { get; set; }
        [MaxLength(450)]
        public string CompanyId { get; set; } = string.Empty;
        public int PersonId { get; set; }
        public Guid EventLogId { get; set; }
        [MaxLength(20)]
        public string EventType { get; set; } = string.Empty;
        /// <summary>When the person tapped, as the tablet reported it (UTC).</summary>
        public DateTime EventDate { get; set; }
        public int? LocationId { get; set; }
        [MaxLength(200)]
        public string? KioskDevice { get; set; }
        [MaxLength(2048)]
        public string? PhotoUrl { get; set; }
        [MaxLength(200)]
        public string? GeoLocation { get; set; }
        [MaxLength(30)]
        public string Reason { get; set; } = string.Empty;
        public DateTime RecordedAt { get; set; }
        public DateTime? ReviewedAt { get; set; }
        [MaxLength(100)]
        public string? Tablet { get; set; }
        /// <summary>Clock-out answers that came with the punch, for when it is accepted.</summary>
        public string? AnswersJson { get; set; }
        public DateTime? AcceptedAt { get; set; }
        [MaxLength(200)]
        public string? AcceptedByName { get; set; }
        public int? AcceptedByPersonId { get; set; }
        [MaxLength(450)]
        public string? AcceptedByCompanyUserId { get; set; }
    }
}
