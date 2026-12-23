using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>
    /// A tablet of one company. It starts as a one-time code made in the web and gets its own key when the
    /// tablet uses that code. Only hashes are kept.
    /// </summary>
    public class KioskDevice
    {
        public int KioskDeviceId { get; set; }
        [MaxLength(450)]
        public string CompanyId { get; set; } = string.Empty;
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;
        /// <summary>A concurrency token, so two tablets can't both use one code.</summary>
        [ConcurrencyCheck, MaxLength(64)]
        public string? CodeHash { get; set; }
        public DateTime? CodeExpiresAt { get; set; }
        [MaxLength(64)]
        public string? KeyHash { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ActivatedAt { get; set; }
        public DateTime? LastSeenAt { get; set; }
        public int? LastLocationId { get; set; }
        public DateTime? RevokedAt { get; set; }
    }
}
