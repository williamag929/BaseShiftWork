using System;

namespace ShiftWork.Api.Services
{
    /// <summary>A kiosk punch was understood but refused; carries the HTTP status to return.</summary>
    public class KioskPunchRejectedException : Exception
    {
        public int StatusCode { get; }

        public string? Reason { get; }

        public TimeSpan? RetryAfter { get; }

        public KioskPunchRejectedException(int statusCode, string message, string? reason = null, TimeSpan? retryAfter = null) : base(message)
        {
            RetryAfter = retryAfter;
            StatusCode = statusCode;
            Reason = reason;
        }
    }
}
