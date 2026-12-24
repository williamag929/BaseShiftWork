using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>
    /// One kind of error of one app version, and how often it happened. It holds nothing that says who: every
    /// text is scrubbed before it is saved, and the company only comes from a valid token.
    /// </summary>
    public class ErrorReport
    {
        public long ErrorReportId { get; set; }
        [MaxLength(10)]
        public string App { get; set; } = string.Empty;
        [MaxLength(30)]
        public string AppVersion { get; set; } = string.Empty;
        [MaxLength(20)]
        public string Platform { get; set; } = string.Empty;
        [MaxLength(30)]
        public string? OsVersion { get; set; }
        [MaxLength(100)]
        public string? DeviceModel { get; set; }
        [MaxLength(200)]
        public string? Screen { get; set; }
        [MaxLength(500)]
        public string Message { get; set; } = string.Empty;
        [MaxLength(4000)]
        public string? Stack { get; set; }
        public bool Fatal { get; set; }
        [MaxLength(64)]
        public string Fingerprint { get; set; } = string.Empty;
        [MaxLength(450)]
        public string? CompanyId { get; set; }
        public DateTime FirstSeen { get; set; }
        public DateTime LastSeen { get; set; }
        public int Count { get; set; }
    }
}
