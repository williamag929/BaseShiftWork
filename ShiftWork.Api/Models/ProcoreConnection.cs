using System;

namespace ShiftWork.Api.Models
{
    /// <summary>
    /// Per-company connection to Procore. One row per CompanyId (multi-tenant).
    /// Holds OAuth credentials, a cached access token, and push preferences.
    /// </summary>
    public class ProcoreConnection
    {
        public int ProcoreConnectionId { get; set; }
        public string CompanyId { get; set; }

        /// <summary>
        /// Procore company id — sent as the "Procore-Company-Id" header on API calls.
        /// </summary>
        public string? ProcoreCompanyId { get; set; }

        // OAuth 2.0 client-credentials app (Procore Data Connection / service account).
        // ClientSecret and AccessToken are stored encrypted: read and write them through ProcoreSecrets.
        public string? ClientId { get; set; }
        public string? ClientSecret { get; set; }

        /// <summary>REST API base. Prod = https://api.procore.com, sandbox = https://sandbox.procore.com.</summary>
        public string BaseUrl { get; set; } = "https://api.procore.com";

        /// <summary>OAuth token endpoint. Prod = https://login.procore.com/oauth/token.</summary>
        public string TokenUrl { get; set; } = "https://login.procore.com/oauth/token";

        // Cached access token (client-credentials grant returns a short-lived token).
        public string? AccessToken { get; set; }
        public DateTime? TokenExpiresAt { get; set; }

        public bool Enabled { get; set; } = false;

        /// <summary>When true, approving a daily report sends it to Procore. The name is from when submitting did; kept to avoid a rename migration.</summary>
        public bool AutoPushOnSubmit { get; set; } = true;

        /// <summary>
        /// When true, per-employee hours are also pushed to Procore Timesheets (timecard entries)
        /// on daily-report submit. Off by default — this is the heavier, per-worker sync.
        /// </summary>
        public bool TimesheetSyncEnabled { get; set; } = false;

        public DateTime? LastSyncAt { get; set; }
        public string? LastSyncStatus { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public Company? Company { get; set; }
    }
}
