using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ShiftWork.Api.DTOs
{
    /// <summary>
    /// Question record returned to both kiosk devices and the mobile app.
    /// </summary>
    public class KioskQuestionDto
    {
        public int QuestionId { get; set; }
        public string CompanyId { get; set; } = string.Empty;
        public string QuestionText { get; set; } = string.Empty;
        /// <summary>"text" | "yes_no" | "multiple_choice"</summary>
        public string QuestionType { get; set; } = "yes_no";
        /// <summary>Parsed list of options; populated only for multiple_choice questions.</summary>
        public List<string>? Options { get; set; }
        public bool IsRequired { get; set; }
        public bool IsActive { get; set; }
        public int DisplayOrder { get; set; }
    }

    /// <summary>
    /// Input DTO for creating a new kiosk question (manager-facing).
    /// </summary>
    public class CreateKioskQuestionDto
    {
        [Required, MaxLength(500)]
        public string QuestionText { get; set; } = string.Empty;
        /// <summary>"text" | "yes_no" | "multiple_choice"</summary>
        [Required]
        public string QuestionType { get; set; } = "yes_no";
        /// <summary>Required when QuestionType is "multiple_choice".</summary>
        public List<string>? Options { get; set; }
        public bool IsRequired { get; set; } = false;
        public bool IsActive { get; set; } = true;
        public int DisplayOrder { get; set; } = 0;
    }

    /// <summary>
    /// Input DTO for updating an existing kiosk question (manager-facing).
    /// </summary>
    public class UpdateKioskQuestionDto
    {
        [Required, MaxLength(500)]
        public string QuestionText { get; set; } = string.Empty;
        [Required]
        public string QuestionType { get; set; } = "yes_no";
        public List<string>? Options { get; set; }
        public bool IsRequired { get; set; }
        public bool IsActive { get; set; }
        public int DisplayOrder { get; set; }
    }

    /// <summary>
    /// Lightweight employee record returned to a kiosk device (no PII beyond name/photo).
    /// </summary>
    public class KioskEmployeeDto
    {
        public int PersonId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? PhotoUrl { get; set; }
        /// <summary>Current real-time shift status, e.g. "OnShift", "OffShift".</summary>
        public string? StatusShiftWork { get; set; }
        /// <summary>True when this employee is never asked for a photo at a kiosk.</summary>
        public bool PhotoExempt { get; set; }
    }

    /// <summary>
    /// Lightweight location record used during kiosk setup.
    /// </summary>
    public class KioskLocationDto
    {
        public int LocationId { get; set; }
        public string CompanyId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Address { get; set; }
        public bool IsActive { get; set; }
    }

    /// <summary>
    /// Per-site behavior switches a kiosk fetches at startup and on each refresh.
    /// </summary>
    public class KioskConfigDto
    {
        public bool RequirePin { get; set; } = true;
        public bool RequirePhoto { get; set; } = true;
        /// <summary>Kiosk questions are shown after a clock-out only.</summary>
        public bool QuestionsOnClockOutOnly { get; set; } = true;
        /// <summary>RSA public key (base64, SubjectPublicKeyInfo) the tablet seals PINs with.</summary>
        public string? PinPublicKey { get; set; }
        /// <summary>The site has an NFC tag, so the tablet tells people they can tap it with their phone.</summary>
        public bool HasNfcTag { get; set; }
    }

    /// <summary>
    /// Request body for the anonymous kiosk clock-in/out endpoint.
    /// </summary>
    public class KioskClockRequest
    {
        public int PersonId { get; set; }
        /// <summary>"ClockIn" or "ClockOut"</summary>
        public string EventType { get; set; } = string.Empty;
        public int? LocationId { get; set; }
        public string? PhotoUrl { get; set; }
        public string? GeoLocation { get; set; }
        public string? KioskDevice { get; set; }
        public List<KioskAnswerRequest>? Answers { get; set; }
        /// <summary>Client-generated id. A repeated id returns the original event instead of creating a second one.</summary>
        public Guid? EventLogId { get; set; }
        /// <summary>When the employee actually tapped (UTC). Defaults to server time. Max 7 days old, not in the future.</summary>
        public DateTime? EventDate { get; set; }
        /// <summary>The employee's PIN, sent by earlier tablet builds.</summary>
        public string? Pin { get; set; }
        /// <summary>RSA-OAEP-SHA256 of "eventLogId|personId|pin", base64, so the tablet never keeps the PIN.</summary>
        public string? PinProof { get; set; }
        /// <summary>Set by the server when the call carries the key of an activated tablet.</summary>
        [JsonIgnore]
        public bool FromActivatedTablet { get; set; }
        /// <summary>Set by the server: which tablet wrong PINs are counted against.</summary>
        [JsonIgnore]
        public string? TabletId { get; set; }
    }

    /// <summary>
    /// A single kiosk question answer embedded in a KioskClockRequest.
    /// </summary>
    /// <summary>One answer sent after a punch. A long text is cut to 500 characters, not refused.</summary>
    public class SubmitKioskAnswerDto
    {
        public Guid ShiftEventId { get; set; }
        public int KioskQuestionId { get; set; }
        public string AnswerText { get; set; } = string.Empty;
    }

    public class KioskAnswerRequest
    {
        public int KioskQuestionId { get; set; }
        public string AnswerText { get; set; } = string.Empty;
    }

    public record AcceptRefusedPunchRequest(string Reason, bool Confirmed = false);

    public record KioskRefusedPageDto(List<KioskRefusedPunchDto> Items, int Total);

    /// <summary>A refused tablet punch, as the office sees it.</summary>
    public class KioskRefusedPunchDto
    {
        public int KioskRefusedPunchId { get; set; }
        public int PersonId { get; set; }
        public string PersonName { get; set; } = string.Empty;
        public string EventType { get; set; } = string.Empty;
        public DateTime EventDate { get; set; }
        /// <summary>The tap in the site's own wall time (yyyy-MM-ddTHH:mm), when the site has a known time zone.</summary>
        public string? LocalTime { get; set; }
        public string? LocationName { get; set; }
        public string? PhotoUrl { get; set; }
        /// <summary>wrong_pin, no_pin, missing_pin, pin_changed, unverifiable, too_old, future, unknown_site, unknown_tag,
        /// nfc_required, no_permission, already_in or not_in.</summary>
        public string Reason { get; set; } = string.Empty;
        /// <summary>"phone" or "tablet".</summary>
        public string Source { get; set; } = string.Empty;
        /// <summary>Whole hours between the tap and its arrival.</summary>
        public int ArrivedLateHours { get; set; }
    }

    /// <summary>
    /// Response after a successful kiosk clock action.
    /// </summary>
    public class KioskClockResponse
    {
        public Guid EventLogId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public DateTime EventDate { get; set; }
        public string PersonName { get; set; } = string.Empty;
    }

    /// <summary>
    /// Payload returned to the kiosk after a clock-out, containing any
    /// urgent bulletins and pending safety items the employee should see.
    /// Capped at 3 items each to keep the interstitial flow short.
    /// </summary>
    public class PostClockoutDto
    {
        public List<KioskBulletinDto> UrgentBulletins { get; set; } = new();
        public List<KioskSafetyDto> PendingSafety { get; set; } = new();
    }

    public class KioskBulletinDto
    {
        public Guid BulletinId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
    }

    public class KioskSafetyDto
    {
        public Guid SafetyContentId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string? TextContent { get; set; }
        public string Type { get; set; } = string.Empty;
        public bool IsAcknowledgmentRequired { get; set; }
    }
}
