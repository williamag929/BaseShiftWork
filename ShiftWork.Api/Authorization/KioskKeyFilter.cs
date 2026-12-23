using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Authorization
{
    /// <summary>For the endpoints a tablet calls without a session: checks its key against the company in the route.</summary>
    public sealed class RequireKioskKeyAttribute : TypeFilterAttribute
    {
        public RequireKioskKeyAttribute() : base(typeof(KioskKeyFilter)) { }
    }

    public sealed class KioskKeyFilter : IAsyncAuthorizationFilter
    {
        public const string Header = "X-Kiosk-Key";
        /// <summary>HttpContext item: the id of the activated tablet whose key came with the call.</summary>
        public const string ActivatedTablet = "kiosk.activated-tablet";

        private readonly IKioskDeviceService _devices;

        public KioskKeyFilter(IKioskDeviceService devices) => _devices = devices;

        /// <summary>With two keys, what was checked and what is read later need not be the same one.</summary>
        public static bool HasSeveralKeys(HttpContext http) => http.Request.Headers[Header].Count > 1;

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var http = context.HttpContext;
            if (HasSeveralKeys(http))
            {
                context.Result = Refusal(KioskAccess.KeyRefused, http);
                return;
            }
            var companyId = context.RouteData.Values["companyId"]?.ToString() ?? string.Empty;
            int? locationId = int.TryParse(http.Request.Query["locationId"], out var site) ? site : null;
            var key = http.Request.Headers[Header].FirstOrDefault();
            var access = await _devices.CheckAsync(companyId, key, http.User, locationId);
            if (access == KioskAccess.Allowed && !string.IsNullOrEmpty(key) && await _devices.IdOfKeyAsync(key) is { } tablet)
                http.Items[ActivatedTablet] = tablet;
            context.Result = Refusal(access, http);
        }

        public static IActionResult? Refusal(KioskAccess access, HttpContext http) => access switch
        {
            // A session that no longer counts is not a tablet: 401 makes the phone app renew it.
            KioskAccess.ActivationRequired when http.Request.Headers.ContainsKey("Authorization") && http.User.Identity?.IsAuthenticated != true =>
                new ObjectResult(new { message = "Sign in again." }) { StatusCode = 401 },
            KioskAccess.KeyRefused => new ObjectResult(new { code = "kiosk_key_refused", message = "This tablet is not allowed. Activate it again with a new code." }) { StatusCode = 401 },
            // 503 and not 401: installed tablets retry a 5xx later, and give up on a punch refused with a 4xx.
            KioskAccess.ActivationRequired => new ObjectResult(new { code = "kiosk_activation_required", message = "This tablet has to be activated with a code." }) { StatusCode = 503 },
            _ => null,
        };
    }

    /// <summary>The same check for the old PIN endpoint, whose company is in the body or comes from the person.</summary>
    public sealed class LegacyPinKioskKeyAttribute : TypeFilterAttribute
    {
        public LegacyPinKioskKeyAttribute() : base(typeof(LegacyPinKioskKeyFilter)) { }
    }

    public sealed class LegacyPinKioskKeyFilter : IAsyncActionFilter
    {
        private readonly IKioskDeviceService _devices;

        public LegacyPinKioskKeyFilter(IKioskDeviceService devices) => _devices = devices;

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var request = context.ActionArguments.Values.OfType<PinVerificationRequest>().FirstOrDefault();
            var companyId = !string.IsNullOrWhiteSpace(request?.CompanyId)
                ? request.CompanyId
                : await _devices.CompanyOfPersonAsync(request?.PersonId ?? 0);
            if (companyId != null)
            {
                var http = context.HttpContext;
                var access = KioskKeyFilter.HasSeveralKeys(http)
                    ? KioskAccess.KeyRefused
                    : await _devices.CheckAsync(companyId, http.Request.Headers[KioskKeyFilter.Header].FirstOrDefault(), http.User);
                context.Result = KioskKeyFilter.Refusal(access, http);
                if (context.Result != null) return;
            }
            await next();
        }
    }
}
