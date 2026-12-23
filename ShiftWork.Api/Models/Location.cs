using System;
using System.Collections.Generic;

namespace ShiftWork.Api.Models
{
    public class Location
    {
        public int LocationId { get; set; }
        public string Name { get; set; }
        public string CompanyId { get; set; }
        public string Address { get; set; }
        public string City { get; set; }
        public string State { get; set; }
        public string? Region { get; set; }
        public string? Street { get; set; }
        public string? Building { get; set; }
        public string? Floor { get; set; }
        public string? Department { get; set; }
        public string Country { get; set; }
        public string ZipCode { get; set; }
        public string GeoCoordinates { get; set; }
        /// <summary>
        /// Geofence radius in meters around <see cref="GeoCoordinates"/>. Used to flag clock-ins/outs
        /// that occur outside the job site's service area. Name is legacy/misleading — kept as-is to
        /// avoid an unrelated rename; the Angular admin form labels it "Service Radius (meters)".
        /// </summary>
        public int RatioMax { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Email { get; set; }
        public string? ExternalCode { get; set; }
        public string TimeZone { get; set; }
        public string? Settings { get; set; }
        public string Status { get; set; }
        public Company Company { get; set; }
        public ICollection<Area> Areas { get; set; }

        /// <summary>
        /// Marks this record as sandbox/demo data seeded during onboarding.
        /// Default false — all existing records are unaffected.
        /// </summary>
        public bool IsSandbox { get; set; } = false;

        /// <summary>When false, kiosks at this site skip the PIN screen. Default true (today's behavior).</summary>
        public bool RequirePin { get; set; } = true;
        /// <summary>When the PIN was last turned on here; tablet punches made before did not ask for one.</summary>
        public DateTime? RequirePinSince { get; set; }
        /// <summary>When false, kiosks at this site skip the camera. Default true (today's behavior).</summary>
        public bool RequirePhoto { get; set; } = true;

        /// <summary>
        /// When true, an employee's own phone punch at this site must come from an NFC tag tap
        /// (POST nfc-punch). Kiosk punches and manager entries are unaffected. Default false.
        /// </summary>
        public bool RequireNfc { get; set; } = false;

        /// <summary>
        /// Random URL-safe key in this site's tag link (https://t.loqzen.com/t/{key}). Server-owned:
        /// created when RequireNfc is first turned on or on regenerate; never taken from a client.
        /// </summary>
        public string? NfcTagKey { get; set; }

        /// <summary>Time of the last accepted NFC tap at this site (UTC).</summary>
        public DateTime? NfcLastTappedAt { get; set; }
    }
}