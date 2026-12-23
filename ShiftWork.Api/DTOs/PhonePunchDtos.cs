using System;

namespace ShiftWork.Api.DTOs
{
    /// <summary>A clock-in or clock-out as the phone app kept it, sent when it could.</summary>
    public class PhonePunchRequest
    {
        /// <summary>Made by the phone at the tap; sending it again returns the first answer.</summary>
        public Guid EventLogId { get; set; }
        /// <summary>Whose punch it is. Must be the signed-in person, so a punch never moves to whoever signs in next.</summary>
        public int PersonId { get; set; }
        /// <summary>"clockin" or "clockout".</summary>
        public string EventType { get; set; } = string.Empty;
        /// <summary>When the person tapped (UTC). Same limits as a tablet punch.</summary>
        public DateTime? EventDate { get; set; }
        public int? LocationId { get; set; }
        public string? GeoLocation { get; set; }
        public string? PhotoUrl { get; set; }
        public string? Device { get; set; }
    }

    public class PhonePunchResponse
    {
        public Guid EventLogId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public DateTime EventDate { get; set; }
        public int? LocationId { get; set; }
        public string GeofenceStatus { get; set; } = "Unknown";
        /// <summary>True when an identical punch was already there and nothing new was recorded.</summary>
        public bool Repeated { get; set; }
    }
}
