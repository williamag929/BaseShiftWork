using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
        private readonly ICompanySettingsService _settingsService;
        private readonly IReplacementService _replacements;
        private readonly IActingPersonService _actingPerson;
        private readonly PushNotificationService _push;

        public ReplacementRequestsController(ShiftWorkContext context, ILogger<ReplacementRequestsController> logger, IMapper mapper, IPeopleService peopleService, INotificationService notificationService, ICompanySettingsService settingsService, IReplacementService replacements, IActingPersonService actingPerson, PushNotificationService push)
        {
            _context = context;
            _logger = logger;
            _mapper = mapper;
            _peopleService = peopleService;
            _notificationService = notificationService;
            _settingsService = settingsService;
            _replacements = replacements;
            _actingPerson = actingPerson;
            _push = push;
        }

        [HttpPost]
        [Authorize(Policy = "replacement-requests.create")]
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
                var settings = await _settingsService.GetOrCreateSettings(companyId);
                if (!settings.AllowEmployeeShiftSwaps)
                {
                    return BadRequest("Shift swaps are disabled for this company.");
                }

                if (await _replacements.CannotOpenAsync(companyId, dto.ShiftId) is { } no)
                {
                    return StatusCode(no.StatusCode, no.Errors[0]);
                }

                var request = new ReplacementRequest
                {
                    ShiftId = dto.ShiftId,
                    CompanyId = companyId,
                    Status = "Open",
                    Notes = dto.Notes,
                    CreatedAt = DateTime.UtcNow
                };

                _context.ReplacementRequests.Add(request);
                await _context.SaveChangesAsync();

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

                // Load schedule details to compose message
                var schedule = await _context.Schedules.FirstOrDefaultAsync(s => s.CompanyId == companyId && s.ScheduleId == request.ShiftId);
                if (schedule != null && (dto.Channel ?? "push").Trim().Equals("push", StringComparison.OrdinalIgnoreCase))
                {
                    var reached = 0;
                    var people = dto.PersonIds.Distinct().ToList();
                    foreach (var personId in people)
                        if (await _push.OfferShiftAsync(companyId, personId, schedule.StartDate)) reached++;
                    return Ok(new { attempted = people.Count, succeeded = reached, failed = people.Count - reached, channel = "push", errors = Array.Empty<string>() });
                }

                var start = schedule?.StartDate.ToLocalTime().ToString("g") ?? "(unknown)";
                var end = schedule?.EndDate.ToLocalTime().ToString("g") ?? "(unknown)";
                var subject = $"Open shift available {start} - {end}";
                var message = $"A shift is open for replacement: {start} - {end}. Reply or open the app to accept.";
                string? actionUrl = null; // could be set to deep link in future

                // Resolve recipients (email/phone)
                var targets = new List<(int personId, string? email, string? phone)>();
                foreach (var pid in dto.PersonIds)
                {
                    var person = await _peopleService.Get(companyId, pid);
                    targets.Add((pid, person?.Email, person?.PhoneNumber));
                }

                var batch = await _notificationService.NotifyReplacementCandidates(companyId, targets, dto.Channel ?? "push", subject, message, actionUrl);
                _logger.LogInformation("Replacement notify completed. Attempted={Attempted} Succeeded={Succeeded}", batch.Attempted, batch.Succeeded);

                return Ok(new { attempted = batch.Attempted, succeeded = batch.Succeeded, failed = batch.Failed, channel = dto.Channel, errors = batch.Errors });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error notifying candidates for replacement request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpPost("{requestId}/accept")]
        [Authorize(Policy = "replacement-requests.update")]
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

                var result = await _replacements.AcceptAsync(companyId, requestId, dto.PersonId, dto.AcceptWarnings, actor);
                if (result.Request == null)
                {
                    return StatusCode(result.StatusCode, new { message = result.Errors.FirstOrDefault(), errors = result.Errors, warnings = result.Warnings });
                }

                return Ok(_mapper.Map<ReplacementRequestDto>(result.Request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error accepting replacement request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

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
