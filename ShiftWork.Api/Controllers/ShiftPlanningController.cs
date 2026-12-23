using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}")]
    public class ShiftPlanningController : ControllerBase
    {
        private const int MostShiftsAtOnce = 200;

        private readonly IShiftCheckService _checks;
        private readonly ISeatRuleService _seats;

        public ShiftPlanningController(IShiftCheckService checks, ISeatRuleService seats)
        {
            _checks = checks;
            _seats = seats;
        }

        [HttpPost("shift-checks")]
        [Authorize(Policy = "schedules.update")]
        public async Task<ActionResult<ShiftCheckResponse>> Check(string companyId, [FromBody] ShiftCheckRequest request)
        {
            if (request.Shifts == null || request.Shifts.Count > MostShiftsAtOnce) return BadRequest();
            return await _checks.CheckAsync(companyId, request.Shifts);
        }

        [HttpPost("shift-checks/candidates")]
        [Authorize(Policy = "schedules.update")]
        public async Task<ActionResult<IReadOnlyList<ShiftCandidateDto>>> Candidates(string companyId, [FromBody] ShiftDraftDto shift) =>
            Ok(await _checks.CandidatesAsync(companyId, shift));

        [HttpGet("seat-rules")]
        [Authorize(Policy = "schedules.read")]
        public async Task<ActionResult<IReadOnlyList<SeatRuleDto>>> GetSeatRules(string companyId) => Ok(await _seats.GetAsync(companyId));

        [HttpPut("seat-rules/{locationId:int}")]
        [Authorize(Policy = "locations.update")]
        public async Task<ActionResult<SeatRuleDto>> PutSeatRule(string companyId, int locationId, [FromBody] SeatRuleRequest request)
        {
            var saved = await _seats.SetAsync(companyId, locationId, request.FixedSeats);
            return saved == null ? NotFound() : saved;
        }
    }
}
