using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Data;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// Applies <see cref="SiteScopeRules"/> to a site-limited member. The limit is on what one sees and does about
    /// others: a member's own things stay theirs. A company route with no rule is refused to them, so a new one is
    /// closed until somebody has decided what it shows.
    /// </summary>
    public class SiteScopeFilter : IAsyncActionFilter
    {
        // Ahead of the model check, so a closed route says it is closed whatever was sent to it.
        public const int RunsAt = -3000;

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var companyId = RouteCompany.Of(context.HttpContext);
            if (string.IsNullOrEmpty(companyId) || context.ActionDescriptor is not ControllerActionDescriptor action)
            {
                await next();
                return;
            }

            var services = context.HttpContext.RequestServices;
            var scope = await services.GetRequiredService<ISiteAccessService>().ScopeAsync(companyId, context.HttpContext.User);
            context.HttpContext.SetSiteScope(scope);
            if (!scope.Limited)
            {
                await next();
                return;
            }

            if (!SiteScopeRules.All.TryGetValue($"{action.ControllerName}.{action.ActionName}", out var rule))
            {
                context.Result = SiteCall.Closed();
                return;
            }
            if (!context.ModelState.IsValid)
            {
                await next();
                return;
            }
            await rule(new SiteCall(context, next, scope, companyId, services.GetRequiredService<ShiftWorkContext>()));
        }
    }

    public sealed class SiteCall
    {
        private readonly ActionExecutingContext _context;
        private readonly ActionExecutionDelegate _next;

        internal SiteCall(ActionExecutingContext context, ActionExecutionDelegate next, SiteScope scope, string companyId, ShiftWorkContext db)
        {
            _context = context;
            _next = next;
            Scope = scope;
            CompanyId = companyId;
            Db = db;
        }

        public SiteScope Scope { get; }
        public ClaimsPrincipal User => _context.HttpContext.User;
        public string CompanyId { get; }
        public ShiftWorkContext Db { get; }

        public T Service<T>() where T : notnull => _context.HttpContext.RequestServices.GetRequiredService<T>();

        public T? Arg<T>(string name) => _context.ActionArguments.TryGetValue(name, out var value) && value is T typed ? typed : default;

        public T Required<T>(string name) => _context.ActionArguments.TryGetValue(name, out var value) && value is T typed
            ? typed
            : throw new InvalidOperationException($"The action has no {name}.");

        public static IActionResult Closed() => new ObjectResult(new { code = "site_limited", message = "Your access is limited to your sites. Ask your manager." })
        {
            StatusCode = 403,
        };

        /// <summary>Answers without running the action.</summary>
        public void Answer(IActionResult result) => _context.Result = result;

        public Task Run() => _next();

        /// <summary>Another site's id answers like one that does not exist.</summary>
        public async Task RunIf(bool allowed)
        {
            if (allowed) await _next();
            else Answer(new NotFoundResult());
        }

        /// <summary>Runs the action and changes what it answered.</summary>
        public async Task Change<T>(Func<T, object?> change)
        {
            var done = await _next();
            if (done.Result is ObjectResult { Value: T value } result) result.Value = change(value);
        }

        public Task Keep<T>(Func<T, bool> keep) => Change<IEnumerable<T>>(all => all.Where(keep).ToList());

        /// <summary>For lists whose action answers "not found" when there is nothing to show.</summary>
        public async Task KeepOrNotFound<T>(Func<T, bool> keep)
        {
            var done = await _next();
            if (done.Result is not ObjectResult { Value: IEnumerable<T> all } result) return;
            var kept = all.Where(keep).ToList();
            if (kept.Count == 0) done.Result = new NotFoundObjectResult("No results found.");
            else result.Value = kept;
        }
    }
}
