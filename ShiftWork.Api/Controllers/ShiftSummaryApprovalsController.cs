using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}/[controller]")]
    public class ShiftSummaryApprovalsController : ControllerBase
    {
        private readonly IShiftSummaryApprovalService _approvals;
        private readonly IActingPersonService _actingPerson;

        public ShiftSummaryApprovalsController(IShiftSummaryApprovalService approvals, IActingPersonService actingPerson)
        {
            _approvals = approvals;
            _actingPerson = actingPerson;
        }

        [HttpPut]
        [Authorize(Policy = "shift-summary-approvals.update")]
        public async Task<IActionResult> Upsert(int companyId, [FromBody] UpdateShiftSummaryApprovalRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Status))
                return BadRequest("Invalid request");

            var companyKey = companyId.ToString();
            var actor = await _actingPerson.ResolveAsync(User, companyKey);
            if (!actor.IsKnown) return StatusCode(403, "Your account is not linked to this company.");

            var result = await _approvals.SetAsync(companyKey, request, actor);
            if (!result.Ok) return StatusCode(result.StatusCode, new { message = result.Error });

            return Ok(new { message = "Saved", request.PersonId, Day = request.Day.Date, request.Status });
        }
    }
}
