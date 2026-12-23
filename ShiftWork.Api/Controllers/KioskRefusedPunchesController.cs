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
        public async Task<ActionResult<IEnumerable<KioskRefusedPunchDto>>> GetAll(string companyId) =>
            Ok(await _kiosk.GetRefusedPunchesAsync(companyId));

        [HttpPost("{refusedPunchId:int}/reviewed")]
        [Authorize(Policy = "shift-events.update")]
        public async Task<IActionResult> Reviewed(string companyId, int refusedPunchId) =>
            await _kiosk.MarkRefusedPunchReviewedAsync(companyId, refusedPunchId) ? NoContent() : NotFound();
    }
}
