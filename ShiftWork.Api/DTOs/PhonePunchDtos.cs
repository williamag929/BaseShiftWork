using System;
using System.Collections.Generic;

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
        /// <summary>The phone's clock when it sent this, to find out how far off that clock is.</summary>
        public DateTime? SentAt { get; set; }
        /// <summary>Saved with the punch; kept with one that is not accepted, for when the office accepts it.</summary>
        public List<KioskAnswerRequest>? Answers { get; set; }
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
        /// <summary>Not zero when the phone's clock was wrong and the time was moved by this much.</summary>
        public int ClockOffsetSeconds { get; set; }
    }
}
