using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    /// <summary>Tablet punches that were not accepted, for the office to look at next to the timesheets.</summary>
    [ApiController]
    [Authorize]
    [Route("api/companies/{companyId}/kiosk-refused-punches")]
    public class KioskRefusedPunchesController : ControllerBase
    {
        private readonly IKioskService _kiosk;

        public KioskRefusedPunchesController(IKioskService kiosk) => _kiosk = kiosk;

        [HttpGet]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<ActionResult<KioskRefusedPageDto>> GetAll(string companyId, [FromQuery] int page = 1) =>
            Ok(await _kiosk.GetRefusedPunchesAsync(companyId, page, HttpContext.SiteScope()));

        [HttpPost("{refusedPunchId:int}/accept")]
        [Authorize(Policy = "shift-events.update")]
        public async Task<IActionResult> Accept(string companyId, int refusedPunchId, [FromBody] AcceptRefusedPunchRequest request,
            [FromServices] ITimesheetDayService days, [FromServices] IActingPersonService acting)
        {
            var problem = await days.AcceptTabletPunchAsync(companyId, refusedPunchId, request.Reason,
                await acting.ResolveAsync(User, companyId), request.Confirmed);
            return problem switch
            {
                null => NoContent(),
                "not_found" => NotFound(),
                _ => Conflict(new { code = problem }),
            };
        }

        [HttpPost("{refusedPunchId:int}/reviewed")]
        [Authorize(Policy = "shift-events.update")]
        public async Task<IActionResult> Reviewed(string companyId, int refusedPunchId) =>
            await _kiosk.MarkRefusedPunchReviewedAsync(companyId, refusedPunchId) ? NoContent() : NotFound();
    }
}
