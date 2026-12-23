using System;
using System.Linq;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Helpers
{
    /// <summary>
    /// Tablet punches per company and person, like the PIN check's limit. The person is in the body, which the
    /// rate-limit middleware does not read, so it is counted here. A tablet keeps a punch told to wait and sends it later.
    /// </summary>
    public sealed class KioskClockLimiter : IDisposable
    {
        public const int PerMinute = 10;

        private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(partition =>
            RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = PerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));

        public bool TryAcquire(string companyId, int personId) => TryAcquire(companyId, personId.ToString());

        public bool TryAcquire(string companyId, string who)
        {
            using var lease = _limiter.AttemptAcquire($"{companyId.ToLowerInvariant()}|{who}");
            return lease.IsAcquired;
        }

        public void Dispose() => _limiter.Dispose();
    }

    public sealed class KioskClockLimitAttribute : ActionFilterAttribute
    {
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var request = context.ActionArguments.Values.OfType<KioskClockRequest>().FirstOrDefault();
            var limiter = context.HttpContext.RequestServices.GetRequiredService<KioskClockLimiter>();
            var companyId = context.RouteData.Values["companyId"]?.ToString() ?? string.Empty;
            if (request != null && !limiter.TryAcquire(companyId, request.PersonId))
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                context.Result = new ObjectResult(new { code = "kiosk_try_later", message = "Too many punches at once. It will be sent again." }) { StatusCode = 429 };
                return;
            }
            await next();
        }
    }

    /// <summary>The same limit for punches from a person's own phone, which keeps one told to wait.</summary>
    public sealed class PhonePunchLimitAttribute : ActionFilterAttribute
    {
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var limiter = context.HttpContext.RequestServices.GetRequiredService<KioskClockLimiter>();
            var companyId = context.RouteData.Values["companyId"]?.ToString() ?? string.Empty;
            // The older route also takes what a manager types for others, which is not limited here.
            var other = context.ActionArguments.Values.OfType<ShiftEventDto>().FirstOrDefault()?.PersonId;
            // An account that gets no claims for the company is limited by itself.
            var user = context.HttpContext.User;
            var caller = int.TryParse(user.FindFirst("personId")?.Value, out var personId)
                ? (other == null || other == personId ? personId.ToString() : null)
                : other == null ? UserClaims.AccountId(user)?.ToString() : null;
            if (caller != null
                && !limiter.TryAcquire($"phone|{companyId}", caller))
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                context.Result = new ObjectResult(new { code = "punch_try_later", message = "Too many punches at once. It will be sent again." }) { StatusCode = 429 };
                return;
            }
            await next();
        }
    }
}
