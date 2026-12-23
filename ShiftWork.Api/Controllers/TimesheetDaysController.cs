using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    /// <summary>One person's day in timesheets: the times, and the corrections made to them.</summary>
    [ApiController]
    [Route("api/companies/{companyId}/timesheet-days/{personId:int}/{day}")]
    public class TimesheetDaysController : ControllerBase
    {
        private readonly ITimesheetDayService _days;
        private readonly IActingPersonService _actingPerson;

        public TimesheetDaysController(ITimesheetDayService days, IActingPersonService actingPerson)
        {
            _days = days;
            _actingPerson = actingPerson;
        }

        [HttpGet]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<IActionResult> Get(string companyId, int personId, DateOnly day) =>
            await _days.GetAsync(companyId, personId, day) is { } found ? Ok(found) : NotFound();

        [HttpPut]
        [Authorize(Policy = "shift-events.update")]
        public async Task<IActionResult> Correct(string companyId, int personId, DateOnly day, [FromBody] CorrectTimesheetDayRequest request)
        {
            var actor = await _actingPerson.ResolveAsync(User, companyId);
            if (!actor.IsKnown) return StatusCode(403, new { code = "not_linked" });

            var result = await _days.CorrectAsync(companyId, personId, day, request, actor);
            return result.Problem switch
            {
                null => Ok(result.Day),
                "not_found" => NotFound(),
                "changed" => Conflict(new { code = result.Problem }),
                _ => BadRequest(new { code = result.Problem }),
            };
        }
    }
}
