using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using ShiftWork.Api.Services;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
     [Route("api/companies/{companyId}/[controller]")]
    public class ScheduleShiftSummariesController : ControllerBase
    {
        private readonly IScheduleShiftSummaryService _scheduleShiftSummaryService;
        private readonly IOvertimeOutlookService _outlook;

        private readonly IOwnHoursService _ownHours;
        private readonly IActingPersonService _actingPerson;

        public ScheduleShiftSummariesController(IScheduleShiftSummaryService scheduleShiftSummaryService, IOvertimeOutlookService outlook,
            IOwnHoursService ownHours, IActingPersonService actingPerson)
        {
            _ownHours = ownHours;
            _actingPerson = actingPerson;
            _scheduleShiftSummaryService = scheduleShiftSummaryService;
            _outlook = outlook;
        }

        [HttpGet]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<IActionResult> Get(string companyId, [FromQuery] DateTime startDate, [FromQuery] DateTime endDate, [FromQuery] int? locationId, [FromQuery] int? personId)
        {
            var summary = await _scheduleShiftSummaryService.GetScheduleShiftSummary(companyId, startDate, endDate, locationId, personId);
            var own = await _ownHours.ForAsync(companyId, await _actingPerson.ResolveAsync(User, companyId));
            foreach (var row in summary) row.OwnApproval = own.Approval(row.PersonId);
            return Ok(summary);
        }

        /// <summary>Who is past the overtime limit this week, or will be with what is planned.</summary>
        [HttpGet("overtime-outlook")]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<IActionResult> GetOvertimeOutlook(string companyId) => Ok(await _outlook.GetAsync(companyId));

        [HttpGet("pay-periods")]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<IActionResult> GetPayPeriods(string companyId) =>
            Ok(await _scheduleShiftSummaryService.GetPayPeriodsAsync(companyId));
    }
}
