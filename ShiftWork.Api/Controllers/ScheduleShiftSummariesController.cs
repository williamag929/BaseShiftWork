using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using ShiftWork.Api.Authorization;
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
            var scope = HttpContext.SiteScope();
            var own = await _ownHours.ForAsync(companyId, await _actingPerson.ResolveAsync(User, companyId)) with { Actor = scope };
            // A day's approval covers every site worked, also those a location filter left out.
            var all = locationId == null || (!scope.Limited && !summary.Any(r => own.People.Contains(r.PersonId)))
                ? summary
                : await _scheduleShiftSummaryService.GetScheduleShiftSummary(companyId, startDate, endDate, null, personId);
            var sites = all.Where(r => r.LocationId != 0).ToLookup(r => (r.PersonId, r.Day), r => r.LocationId);
            foreach (var row in summary)
            {
                var worked = sites[(row.PersonId, row.Day)].ToList();
                row.OwnApproval = own.Approval(row.PersonId, worked);
                row.NeedsBothSites = worked.Any(site => !scope.Sees(site));
            }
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
