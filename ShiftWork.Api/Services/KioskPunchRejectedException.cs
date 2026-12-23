using System;

namespace ShiftWork.Api.Services
{
    /// <summary>A kiosk punch was understood but refused; carries the HTTP status to return.</summary>
    public class KioskPunchRejectedException : Exception
    {
        public int StatusCode { get; }

        public string? Reason { get; }

        public KioskPunchRejectedException(int statusCode, string message, string? reason = null) : base(message)
        {
            StatusCode = statusCode;
            Reason = reason;
        }
    }
}
