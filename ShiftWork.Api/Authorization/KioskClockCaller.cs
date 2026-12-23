using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// Without a tablet's key, a signed-in person is held to the same rule as everywhere: their own times, unless
    /// they may correct. Tablets that have no key yet send no session and are not affected.
    /// </summary>
    public sealed class KioskClockCallerAttribute : ActionFilterAttribute
    {
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var http = context.HttpContext;
            var request = context.ActionArguments.Values.OfType<KioskClockRequest>().FirstOrDefault();
            if (request != null && http.Items[KioskKeyFilter.ActivatedTablet] == null && http.User.Identity?.IsAuthenticated == true)
            {
                var companyId = context.RouteData.Values["companyId"]?.ToString() ?? string.Empty;
                var caller = await http.RequestServices.GetRequiredService<IPunchCallerService>().ResolveAsync(http.User, companyId);
                if (!caller.MayCorrect && caller.PersonId != request.PersonId)
                {
                    context.Result = new ObjectResult(new { code = "other_person", message = "You can only record your own times." }) { StatusCode = 403 };
                    return;
                }
            }
            await next();
        }
    }
}
