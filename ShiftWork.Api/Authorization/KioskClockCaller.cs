using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// Without a tablet's key, only somebody who may correct times uses the tablet's route with a session: everyone
    /// else has the routes of their own app, with their stricter checks. Tablets that have no key yet send no session
    /// and are not affected.
    /// </summary>
    public sealed class KioskClockCallerAttribute : ActionFilterAttribute
    {
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var http = context.HttpContext;
            if (http.Items[KioskKeyFilter.ActivatedTablet] == null && http.User.Identity?.IsAuthenticated == true)
            {
                var companyId = context.RouteData.Values["companyId"]?.ToString() ?? string.Empty;
                var caller = await http.RequestServices.GetRequiredService<IPunchCallerService>().ResolveAsync(http.User, companyId);
                if (!caller.MayCorrect)
                {
                    context.Result = new ObjectResult(new { code = "no_permission", message = "Use your own app, or a tablet activated with its code." }) { StatusCode = 403 };
                    return;
                }
            }
            await next();
        }
    }
}
