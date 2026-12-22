using System;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// Permissions are checked for the company in the route, but many request bodies also carry a
    /// CompanyId that used to reach the database. The route always wins, so a body can't write to
    /// another company.
    /// </summary>
    public class RouteCompanyFilter : IActionFilter
    {
        public void OnActionExecuting(ActionExecutingContext context)
        {
            var companyId = context.HttpContext.GetRouteValue("companyId")?.ToString();
            if (string.IsNullOrEmpty(companyId)) return;

            foreach (var argument in context.ActionArguments.Values)
            {
                if (argument == null || argument is string) continue;
                var property = argument.GetType().GetProperty("CompanyId");
                if (property is { CanWrite: true } && property.PropertyType == typeof(string) && property.GetIndexParameters().Length == 0)
                    property.SetValue(argument, companyId);
            }
        }

        public void OnActionExecuted(ActionExecutedContext context) { }
    }
}
