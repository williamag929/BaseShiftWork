using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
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

        private readonly IOwnHoursService _ownHours;
        private readonly IAuthorizationService _authorization;
        private readonly string _photoBucket;

        public TimesheetDaysController(ITimesheetDayService days, IActingPersonService actingPerson, IOwnHoursService ownHours,
            IAuthorizationService authorization, IConfiguration configuration)
        {
            _ownHours = ownHours;
            _authorization = authorization;
            _photoBucket = PhotoFile.Bucket(configuration);
            _days = days;
            _actingPerson = actingPerson;
        }

        [HttpGet]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<IActionResult> Get(string companyId, int personId, DateOnly day) =>
            await _days.GetAsync(companyId, personId, day) is { } found
                ? Ok(await ForViewerAsync(companyId, found, await _actingPerson.ResolveAsync(User, companyId)))
                : NotFound();

        [HttpPut]
        [Authorize(Policy = "shift-events.update")]
        public async Task<IActionResult> Correct(string companyId, int personId, DateOnly day, [FromBody] CorrectTimesheetDayRequest request)
        {
            var actor = await _actingPerson.ResolveAsync(User, companyId);
            if (!actor.IsKnown) return StatusCode(403, new { code = "not_linked" });

            var result = await _days.CorrectAsync(companyId, personId, day, request, actor);
            return result.Problem switch
            {
                null => Ok(await ForViewerAsync(companyId, result.Day!, actor)),
                "not_found" => NotFound(),
                "changed" => Conflict(new { code = result.Problem }),
                _ => BadRequest(new { code = result.Problem }),
            };
        }

        private async Task<TimesheetDayDto> ForViewerAsync(string companyId, TimesheetDayDto day, ActingPerson actor)
        {
            var seesPhotos = await MayAsync("shift-events.update") || await MayAsync(OwnHoursService.ApprovePermission);
            return day with
            {
                OwnApproval = (await _ownHours.ForAsync(companyId, actor) with { Actor = HttpContext.SiteScope() }).Approval(day.PersonId,
                    await _ownHours.SitesOfDayAsync(companyId, day.PersonId, day.Day)),
                Shifts = day.Shifts.Select(s => s with
                {
                    // A tablet sends the address of its photo: only our own storage is ever loaded.
                    Photos = seesPhotos
                        ? s.Photos?.Select(p => PhotoLinks.IsOurs(p.PhotoUrl, _photoBucket) ? p : p with { PhotoUrl = null }).ToList()
                        : null,
                }).ToList(),
            };
        }

        private async Task<bool> MayAsync(string policy) =>
            (await _authorization.AuthorizeAsync(User, HttpContext, policy)).Succeeded;
    }
}
