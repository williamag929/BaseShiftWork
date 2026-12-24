using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    /// <summary>Errors of the phone and tablet apps. Signed out too: a crash can happen on the sign-in screen.</summary>
    [ApiController]
    [Route("api/error-reports")]
    public class ErrorReportsController : ControllerBase
    {
        private readonly IErrorReportService _reports;

        public ErrorReportsController(IErrorReportService reports) => _reports = reports;

        [HttpPost]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.ErrorReports)]
        [RequestSizeLimit(64 * 1024)]
        public async Task<IActionResult> Report([FromBody] ErrorReportRequest request)
        {
            var company = await _reports.CompanyOfAsync(User, request.CompanyId, Request.Headers["X-Kiosk-Key"]);
            // Behind a proxy that hides the real address every caller would share one, so it is not counted then.
            await _reports.RecordAsync(request, company, ClientAddress.IsShared(HttpContext) ? null : ClientAddress.Of(HttpContext));
            return Accepted();
        }
    }
}
