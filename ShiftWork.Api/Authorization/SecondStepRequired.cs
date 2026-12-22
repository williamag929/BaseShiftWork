using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// An Admin without a second step gets nothing from the company until it is on. Asked here, once for every
    /// route, because many routes only ask for a session.
    /// </summary>
    public class SecondStepRequired
    {
        public const string Claim = "second_step_required";
        private readonly RequestDelegate _next;

        public SecondStepRequired(RequestDelegate next) => _next = next;

        public Task InvokeAsync(HttpContext context)
        {
            if (!context.User.HasClaim(c => c.Type == Claim)) return _next(context);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return context.Response.WriteAsJsonAsync(new AccountError(Claim));
        }
    }
}
