using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}/replacement-requests")]
    public class ReplacementRequestsController : ControllerBase
    {
        private readonly ShiftWorkContext _context;
        private readonly ILogger<ReplacementRequestsController> _logger;
        private readonly IMapper _mapper;
        private readonly IPeopleService _peopleService;
        private readonly INotificationService _notificationService;
        private readonly IShiftOfferService _offers;
        private readonly IReplacementService _replacements;
        private readonly IActingPersonService _actingPerson;
        private readonly PushNotificationService _push;

        public ReplacementRequestsController(ShiftWorkContext context, ILogger<ReplacementRequestsController> logger, IMapper mapper, IPeopleService peopleService, INotificationService notificationService, IShiftOfferService offers, IReplacementService replacements, IActingPersonService actingPerson, PushNotificationService push)
        {
            _context = context;
            _logger = logger;
            _mapper = mapper;
            _peopleService = peopleService;
            _notificationService = notificationService;
            _offers = offers;
            _replacements = replacements;
            _actingPerson = actingPerson;
            _push = push;
        }

        [HttpPost]
        [Authorize(Policy = "replacement-requests.open")]
        [ProducesResponseType(typeof(ReplacementRequestDto), 201)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ReplacementRequestDto>> CreateReplacementRequest(string companyId, [FromBody] CreateReplacementRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                if (await _replacements.CannotOpenAsync(companyId, dto.ShiftId) is { } no)
                {
                    return StatusCode(no.StatusCode, no.Errors[0]);
                }

                var request = await _replacements.OpenRequestAsync(companyId, dto.ShiftId, dto.Notes);

                var result = _mapper.Map<ReplacementRequestDto>(request);
                return CreatedAtAction(nameof(GetReplacementRequest), new { companyId, requestId = request.RequestId }, result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating replacement request");
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpGet("{requestId}")]
        [Authorize(Policy = "replacement-requests.read")]
        [ProducesResponseType(typeof(ReplacementRequestDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ReplacementRequestDto>> GetReplacementRequest(string companyId, int requestId)
        {
            try
            {
                var request = await _context.ReplacementRequests
                    .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.RequestId == requestId);

                if (request == null)
                {
                    return NotFound();
                }

                return Ok(_mapper.Map<ReplacementRequestDto>(request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving replacement request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpPost("{requestId}/notify")]
        [Authorize(Policy = "replacement-requests.update")]
        [ProducesResponseType(200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> NotifyReplacementCandidates(string companyId, int requestId, [FromBody] NotifyReplacementDto dto)
        {
            try
            {
                var request = await _context.ReplacementRequests
                    .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.RequestId == requestId);

                if (request == null)
                {
                    return NotFound();
                }

                if (request.Status != "Open")
                {
                    return Conflict($"Request is already {request.Status}");
                }
                if (await _replacements.CannotOpenAsync(companyId, request.ShiftId) is { } no)
                {
                    return StatusCode(no.StatusCode, no.Errors[0]);
                }
                var schedule = await _context.Schedules.AsNoTracking().FirstAsync(s => s.CompanyId == companyId && s.ScheduleId == request.ShiftId);
                if (!ShiftSnapshot.IsVisible(schedule.Status))
                {
                    return Conflict("Publish the shift before offering it.");
                }

                var actor = await _actingPerson.ResolveAsync(User, companyId);
                var asked = dto.PersonIds.Distinct().ToList();
                var offered = await _offers.OfferAsync(companyId, request, schedule, asked, actor);
                var channel = string.IsNullOrWhiteSpace(dto.Channel) ? "push" : dto.Channel.Trim().ToLowerInvariant();
                var reached = 0;
                var errors = new List<string>();
                var silent = new List<int>();
                foreach (var personId in offered)
                {
                    var (wanted, _) = await _replacements.WouldGetAsync(companyId, schedule, personId);
                    var span = WorkSpan.Of(wanted.StartDate, wanted.EndDate);
                    if (channel == "push")
                    {
                        if (await _push.OfferShiftAsync(companyId, personId, span.Start)) reached++;
                        else silent.Add(personId);
                        continue;
                    }

                    var person = await _peopleService.Get(companyId, personId);
                    var (subject, message) = _push.ShiftOfferMessage(person?.PreferredLanguage, span.Start, span.End);
                    if (channel == "email") message = System.Net.WebUtility.HtmlEncode(message);
                    var batch = await _notificationService.NotifyReplacementCandidates(companyId,
                        new[] { (personId, person?.Email, person?.PhoneNumber) }, channel, subject, message, null);
                    reached += batch.Succeeded;
                    errors.AddRange(batch.Errors);
                }

                var cannotAnswer = await _offers.CannotAnswerAsync(companyId, offered, silent);
                return Ok(new { attempted = asked.Count, succeeded = reached, failed = offered.Count - reached, offered = offered.Count, channel, errors, cannotAnswer });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error notifying candidates for replacement request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>Who was asked about this shift and what each one said.</summary>
        [HttpGet("shift/{shiftId}/offers")]
        [Authorize(Policy = "replacement-requests.answers")]
        public async Task<ActionResult<ShiftOffersDto>> GetShiftOffers(string companyId, int shiftId) =>
            await _offers.ForShiftAsync(companyId, shiftId);

        /// <summary>Who said yes and waits for a manager, so that it is found without the notice.</summary>
        [HttpGet("waiting")]
        [Authorize(Policy = "replacement-requests.answers")]
        public async Task<ActionResult<IEnumerable<WaitingOfferDto>>> GetWaitingOffers(string companyId) =>
            Ok(await _offers.WaitingAsync(companyId));

        [HttpPost("{requestId}/accept")]
        [Authorize(Policy = "replacement-requests.give")]
        [ProducesResponseType(200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(409)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> AcceptReplacementRequest(string companyId, int requestId, [FromBody] AcceptReplacementDto dto)
        {
            try
            {
                var actor = await _actingPerson.ResolveAsync(User, companyId);
                if (!actor.IsKnown)
                {
                    return StatusCode(403, "Your account is not linked to this company.");
                }

                // Setting the rules aside for oneself takes somebody who may edit the schedule.
                var acceptWarnings = dto.AcceptWarnings && (dto.PersonId != actor.PersonId || await MayEditSchedulesAsync());
                var result = await _replacements.AcceptAsync(companyId, requestId, dto.PersonId, acceptWarnings, actor, dto.Version);
                if (result.Request == null)
                {
                    var code = result.Errors.Contains(ReplacementService.ShiftChanged) ? "changed" : null;
                    return StatusCode(result.StatusCode, new { code, message = result.Errors.FirstOrDefault(), errors = result.Errors, warnings = result.Warnings });
                }

                return Ok(_mapper.Map<ReplacementRequestDto>(result.Request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error accepting replacement request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        private async Task<bool> MayEditSchedulesAsync() =>
            (await HttpContext.RequestServices.GetRequiredService<IAuthorizationService>()
                .AuthorizeAsync(User, HttpContext, "schedules.update")).Succeeded;

        [HttpDelete("{requestId}")]
        [Authorize(Policy = "replacement-requests.delete")]
        [ProducesResponseType(204)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> CancelReplacementRequest(string companyId, int requestId)
        {
            try
            {
                var request = await _context.ReplacementRequests
                    .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.RequestId == requestId);

                if (request == null)
                {
                    return NotFound();
                }

                request.Status = "Cancelled";
                await _context.SaveChangesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cancelling replacement request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }
    }
}
