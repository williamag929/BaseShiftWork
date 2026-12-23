using System;
using System.Collections.Generic;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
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
            await rule(new SiteCall(context, next, scope, companyId, services.GetRequiredService<ShiftWorkContext>(),
                SiteScopeRules.Answers.GetValueOrDefault($"{action.ControllerName}.{action.ActionName}")));
        }
    }

    public sealed class SiteCall
    {
        private readonly ActionExecutingContext _context;
        private readonly ActionExecutionDelegate _next;
        private readonly Type? _answers;

        internal SiteCall(ActionExecutingContext context, ActionExecutionDelegate next, SiteScope scope, string companyId, ShiftWorkContext db, Type? answers)
        {
            _answers = answers;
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
        /// <summary>The call came with the key of an activated tablet, which is trusted as a tablet whoever is signed in.</summary>
        public bool FromTablet => _context.HttpContext.Items[KioskKeyFilter.ActivatedTablet] != null;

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

        /// <summary>
        /// Runs the action and changes what it answered. An answer of another type than the one declared for the rule
        /// is refused rather than let through as it is.
        /// </summary>
        public Task Change<T>(Func<T, object?> change) => ChangeAsync<T>(value => Task.FromResult(change(value)));

        public async Task ChangeAsync<T>(Func<T, Task<object?>> change)
        {
            var done = await _next();
            if (Failed(done)) return;
            if (_answers == typeof(T) && done.Result is ObjectResult { Value: T value } result) result.Value = await change(value);
            else done.Result = Closed();
        }

        private static bool Failed(ActionExecutedContext done) =>
            (done.Exception != null && !done.ExceptionHandled) || done.Result is IStatusCodeActionResult { StatusCode: >= 300 };

        public Task Keep<T>(Func<T, bool> keep) => Change<IEnumerable<T>>(all => all.Where(keep).ToList());

        /// <summary>
        /// For lists whose action answers "not found" when there is nothing to show. Somebody with no sites gets an
        /// empty list instead: nothing is missing, there is just nothing of theirs.
        /// </summary>
        public async Task KeepOrNotFound<T>(Func<T, bool> keep)
        {
            var done = await _next();
            if (Scope.Sites.Count == 0 && done.Result is IStatusCodeActionResult { StatusCode: 404 })
                done.Result = new OkObjectResult(new List<T>());
            if (Failed(done)) return;
            if (_answers != typeof(IEnumerable<T>) || done.Result is not ObjectResult { Value: IEnumerable<T> all } result)
            {
                done.Result = Closed();
                return;
            }
            var kept = all.Where(keep).ToList();
            if (kept.Count == 0 && Scope.Sites.Count > 0) done.Result = new NotFoundObjectResult("No results found.");
            else result.Value = kept;
        }
    }
}
