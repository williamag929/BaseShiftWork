using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ShiftWork.Api.Authorization
{
    public static class RouteCompany
    {
        /// <summary>The company a request is about: "companyId" in the route, or "id" in api/companies/{id}.</summary>
        public static string? Of(HttpContext http) => http.GetRouteValue("companyId")?.ToString() ?? http.GetRouteValue("id")?.ToString();
    }
}
