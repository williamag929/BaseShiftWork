using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.DTOs
{
    public class CreateKioskDeviceDto
    {
        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>The only time a code can be read.</summary>
    public class KioskDeviceCodeDto
    {
        public int KioskDeviceId { get; set; }
        public string Code { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
    }

    public class KioskDeviceDto
    {
        public int KioskDeviceId { get; set; }
        public string Name { get; set; } = string.Empty;
        /// <summary>"pending" | "expired" | "active" | "off"</summary>
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime? ActivatedAt { get; set; }
        public DateTime? LastSeenAt { get; set; }
        public string? LocationName { get; set; }
    }

    /// <summary>Whether tablets without a key may still punch.</summary>
    public class KioskKeySettingDto
    {
        public bool Required { get; set; }
    }

    public class KioskActivateRequest
    {
        [Required, MaxLength(40)]
        public string Code { get; set; } = string.Empty;
        /// <summary>Sent by a tablet that already belongs to a company, so it can't move to another by mistake.</summary>
        public string? ExpectedCompanyId { get; set; }
    }

    public class KioskActivationDto
    {
        public string DeviceKey { get; set; } = string.Empty;
        public string CompanyId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }
}
