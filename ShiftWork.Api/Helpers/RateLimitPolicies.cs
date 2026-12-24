using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace ShiftWork.Api.Helpers
{
    /// <summary>Names and registration of the API's rate-limit policies.</summary>
    public static class RateLimitPolicies
    {
        /// <summary>Company-scoped PIN check: 5 attempts per 5 minutes per (client IP, company, person).</summary>
        public const string PinVerify = "pin-verify";

        /// <summary>Deprecated /api/auth/verify-pin: 30 attempts per minute per client IP.</summary>
        public const string PinVerifyLegacy = "pin-verify-legacy";

        /// <summary>Accounts: 30 sign-ins, codes or links per 15 minutes per client IP.</summary>
        public const string AccountSignIn = "account-sign-in";

        /// <summary>Accounts: 10 requests that send an email per 15 minutes per client IP.</summary>
        public const string AccountEmail = "account-email";

        /// <summary>Tablet activation: 30 codes per 15 minutes per client IP.</summary>
        public const string KioskActivate = "kiosk-activate";

        /// <summary>Error reports of the apps: 30 per 15 minutes per client IP.</summary>
        public const string ErrorReports = "error-reports";

        public static void AddAccountPolicies(this RateLimiterOptions options)
        {
            options.AddPolicy(AccountSignIn, http => PerAddress(http, 30));
            options.AddPolicy(AccountEmail, http => PerAddress(http, 10));
            options.AddPolicy(KioskActivate, http => PerAddress(http, 30));
            options.AddPolicy(ErrorReports, http => PerAddress(http, 30));
        }

        // Without a real address the limit would stop everybody at once. The lock per email still applies.
        private static RateLimitPartition<string> PerAddress(HttpContext http, int permits) => ClientAddress.IsShared(http)
            ? RateLimitPartition.GetNoLimiter("shared")
            : RateLimitPartition.GetFixedWindowLimiter(ClientAddress.Of(http)!, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true,
            });

        public const int PinVerifyPermitLimit = 5;
        public static readonly TimeSpan PinVerifyWindow = TimeSpan.FromMinutes(5);

        public static void AddPinVerifyPolicies(this RateLimiterOptions options)
        {
            options.AddPolicy(PinVerify, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(PinVerifyPartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = PinVerifyPermitLimit,
                    Window = PinVerifyWindow,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }));

            options.AddPolicy(PinVerifyLegacy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(ClientIp(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }));
        }

        /// <summary>
        /// One bucket per client IP + company + person, so a guessing run against one employee is
        /// throttled without locking out co-workers who punch in from the same kiosk.
        /// </summary>
        public static string PinVerifyPartitionKey(HttpContext httpContext)
        {
            var companyId = httpContext.Request.RouteValues.TryGetValue("companyId", out var c) ? c?.ToString() : null;
            var personId = httpContext.Request.RouteValues.TryGetValue("personId", out var p) ? p?.ToString() : null;
            return $"{ClientIp(httpContext)}|{companyId}|{personId}";
        }

        private static string ClientIp(HttpContext httpContext) =>
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
