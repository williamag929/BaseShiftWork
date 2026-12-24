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
    [Route("api/companies/{companyId}/timeoff-requests")]
    public class TimeOffRequestsController : ControllerBase
    {
        private readonly ShiftWorkContext _context;
        private readonly ILogger<TimeOffRequestsController> _logger;
        private readonly IMapper _mapper;
    private readonly IPeopleService _peopleService;
        private readonly ITimeOffDecisionService _decisions;
        private readonly PushNotificationService _push;
        private readonly IActingPersonService _actingPerson;

        public TimeOffRequestsController(ShiftWorkContext context, ILogger<TimeOffRequestsController> logger, IMapper mapper, IPeopleService peopleService, PushNotificationService push, ITimeOffDecisionService decisions, IActingPersonService actingPerson)
        {
            _context = context;
            _logger = logger;
            _mapper = mapper;
            _peopleService = peopleService;
            _push = push;
            _decisions = decisions;
            _actingPerson = actingPerson;
        }

        private async Task<bool> MayDecideAsync(IAuthorizationService authorization) =>
            (await authorization.AuthorizeAsync(User, "timeoff-requests.approve")).Succeeded;

        private async Task<bool> IsOwnOrMayDecideAsync(string companyId, int personId, IAuthorizationService authorization) =>
            (await _actingPerson.ResolveAsync(User, companyId)).PersonId == personId || await MayDecideAsync(authorization);

        /// <summary>
        /// Get all time off requests for a company with optional filters
        /// </summary>
        [HttpGet]
        [Authorize(Policy = "timeoff-requests.read")]
        [ProducesResponseType(typeof(IEnumerable<TimeOffRequestDto>), 200)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<TimeOffRequestDto>>> GetTimeOffRequests(
            string companyId,
            [FromQuery] int? personId = null,
            [FromQuery] string? status = null,
            [FromQuery] DateTime? startDate = null,
            [FromQuery] DateTime? endDate = null,
            [FromServices] IAuthorizationService? authorization = null)
        {
            try
            {
                var query = _context.TimeOffRequests
                    .Include(t => t.Person)
                    .Include(t => t.Approver)
                    .Where(t => t.CompanyId == companyId);

                var mayDecide = authorization != null && await MayDecideAsync(authorization);
                if (!mayDecide)
                {
                    // Nobody's id is 0: a caller who is no person and may not decide sees nothing.
                    var own = (await _actingPerson.ResolveAsync(User, companyId)).PersonId ?? 0;
                    query = query.Where(t => t.PersonId == own);
                }

                if (personId.HasValue)
                {
                    query = query.Where(t => t.PersonId == personId.Value);
                }

                if (!string.IsNullOrEmpty(status))
                {
                    query = query.Where(t => t.Status == status);
                }

                if (startDate.HasValue)
                {
                    query = query.Where(t => t.EndDate >= startDate.Value);
                }

                if (endDate.HasValue)
                {
                    query = query.Where(t => t.StartDate <= endDate.Value);
                }

                var requests = await query.OrderByDescending(t => t.CreatedAt).ToListAsync();

                var balances = mayDecide
                    ? await _decisions.PendingBalancesAsync(companyId, requests)
                    : null;

                var dtos = requests.Select(r => new TimeOffRequestDto
                {
                    TimeOffRequestId = r.TimeOffRequestId,
                    CompanyId = r.CompanyId,
                    PersonId = r.PersonId,
                    PersonName = r.Person?.Name,
                    Type = r.Type,
                    StartDate = r.StartDate,
                    EndDate = r.EndDate,
                    IsPartialDay = r.IsPartialDay,
                    PartialStartTime = r.PartialStartTime,
                    PartialEndTime = r.PartialEndTime,
                    Reason = r.Reason,
                    Status = r.Status,
                    CreatedAt = r.CreatedAt,
                    ApprovedBy = r.ApprovedBy,
                    ApproverName = r.Approver?.Name,
                    ApprovedAt = r.ApprovedAt,
                    ApprovalNotes = r.ApprovalNotes,
                    HoursRequested = r.HoursRequested,
                    PtoBalanceBefore = r.PtoBalanceBefore,
                    PtoBalanceAfter = r.PtoBalanceAfter,
                    PtoBalanceNow = r.Status == "Pending" && balances != null && balances.TryGetValue(r.PersonId, out var balance) ? balance : null
                });

                return Ok(dtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving time off requests for company {CompanyId}", companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Get a specific time off request by ID
        /// </summary>
        [HttpGet("{requestId}")]
        [Authorize(Policy = "timeoff-requests.read")]
        [ProducesResponseType(typeof(TimeOffRequestDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<TimeOffRequestDto>> GetTimeOffRequest(string companyId, int requestId, [FromServices] IAuthorizationService authorization)
        {
            try
            {
                var request = await _context.TimeOffRequests
                    .Include(t => t.Person)
                    .Include(t => t.Approver)
                    .FirstOrDefaultAsync(t => t.CompanyId == companyId && t.TimeOffRequestId == requestId);

                if (request == null || !await IsOwnOrMayDecideAsync(companyId, request.PersonId, authorization))
                {
                    return NotFound();
                }

                var dto = new TimeOffRequestDto
                {
                    TimeOffRequestId = request.TimeOffRequestId,
                    CompanyId = request.CompanyId,
                    PersonId = request.PersonId,
                    PersonName = request.Person?.Name,
                    Type = request.Type,
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    IsPartialDay = request.IsPartialDay,
                    PartialStartTime = request.PartialStartTime,
                    PartialEndTime = request.PartialEndTime,
                    Reason = request.Reason,
                    Status = request.Status,
                    CreatedAt = request.CreatedAt,
                    ApprovedBy = request.ApprovedBy,
                    ApproverName = request.Approver?.Name,
                    ApprovedAt = request.ApprovedAt,
                    ApprovalNotes = request.ApprovalNotes,
                    HoursRequested = request.HoursRequested,
                    PtoBalanceBefore = request.PtoBalanceBefore,
                    PtoBalanceAfter = request.PtoBalanceAfter
                };

                return Ok(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving time off request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Create a new time off request
        /// </summary>
        [HttpPost]
        [Authorize(Policy = "timeoff-requests.create")]
        [ProducesResponseType(typeof(TimeOffRequestDto), 201)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<TimeOffRequestDto>> CreateTimeOffRequest(string companyId, [FromBody] CreateTimeOffRequestDto dto, [FromServices] IAuthorizationService authorization)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!await IsOwnOrMayDecideAsync(companyId, dto.PersonId, authorization))
            {
                return StatusCode(403, "Only who decides time off can ask for somebody else.");
            }

            try
            {
                var (firstDay, lastDay) = await _decisions.CalendarDaysAsync(companyId, dto.StartDate, dto.EndDate);
                var totalHours = _decisions.CalculateHours(firstDay, lastDay, dto.IsPartialDay, dto.PartialStartTime, dto.PartialEndTime);

                var request = new TimeOffRequest
                {
                    CompanyId = companyId,
                    PersonId = dto.PersonId,
                    Type = dto.Type,
                    StartDate = dto.StartDate,
                    EndDate = dto.EndDate,
                    IsPartialDay = dto.IsPartialDay,
                    PartialStartTime = dto.PartialStartTime,
                    PartialEndTime = dto.PartialEndTime,
                    Reason = dto.Reason,
                    Status = "Pending",
                    CreatedAt = DateTime.UtcNow,
                    HoursRequested = totalHours
                };

                if (await _decisions.OverlapsApprovedAsync(request))
                {
                    return BadRequest("This time off request overlaps with an existing approved request.");
                }

                _context.TimeOffRequests.Add(request);
                await _context.SaveChangesAsync();

                // Reload with navigation properties
                request = await _context.TimeOffRequests
                    .Include(t => t.Person)
                    .FirstOrDefaultAsync(t => t.TimeOffRequestId == request.TimeOffRequestId);

                var result = new TimeOffRequestDto
                {
                    TimeOffRequestId = request!.TimeOffRequestId,
                    CompanyId = request.CompanyId,
                    PersonId = request.PersonId,
                    PersonName = request.Person?.Name,
                    Type = request.Type,
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    IsPartialDay = request.IsPartialDay,
                    PartialStartTime = request.PartialStartTime,
                    PartialEndTime = request.PartialEndTime,
                    Reason = request.Reason,
                    Status = request.Status,
                    CreatedAt = request.CreatedAt,
                    HoursRequested = request.HoursRequested
                };

                return CreatedAtAction(nameof(GetTimeOffRequest), 
                    new { companyId, requestId = request.TimeOffRequestId }, result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating time off request");
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Approve or deny a time off request. The approver is the signed-in user; approverId is ignored
        /// and only accepted so older clients keep working.
        /// </summary>
        [HttpPatch("{requestId}/approve")]
        [Authorize(Policy = "timeoff-requests.approve")]
        [ProducesResponseType(typeof(TimeOffRequestDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<TimeOffRequestDto>> ApproveTimeOffRequest(
            string companyId, 
            int requestId, 
            [FromBody] ApproveTimeOffRequestDto dto,
            [FromQuery] int? approverId = null)
        {
            try
            {
                var actor = await _actingPerson.ResolveAsync(User, companyId);
                if (!actor.IsKnown)
                {
                    return StatusCode(403, "Your account is not linked to this company.");
                }

                var decision = await _decisions.DecideAsync(companyId, requestId, dto.Approved, dto.Notes, actor);
                if (decision.Request == null)
                {
                    return decision.StatusCode == 404 ? NotFound() : StatusCode(decision.StatusCode, decision.Error);
                }

                // Reload with approver
                var request = await _context.TimeOffRequests
                    .Include(t => t.Person)
                    .Include(t => t.Approver)
                    .FirstOrDefaultAsync(t => t.TimeOffRequestId == requestId);

                // The decision is saved, so a notification that fails must not look like a failed decision.
                try
                {
                    var (firstDay, lastDay) = await _decisions.CalendarDaysAsync(companyId, decision.Request.StartDate, decision.Request.EndDate);
                    await _push.NotifyTimeOffDecidedAsync(companyId, decision.Request.PersonId, firstDay, lastDay, dto.Approved);
                }
                catch (Exception nEx)
                {
                    _logger.LogWarning(nEx, "Failed to send time-off notification for request {RequestId}", requestId);
                }

                var result = new TimeOffRequestDto
                {
                    TimeOffRequestId = request!.TimeOffRequestId,
                    CompanyId = request.CompanyId,
                    PersonId = request.PersonId,
                    PersonName = request.Person?.Name,
                    Type = request.Type,
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    IsPartialDay = request.IsPartialDay,
                    PartialStartTime = request.PartialStartTime,
                    PartialEndTime = request.PartialEndTime,
                    Reason = request.Reason,
                    Status = request.Status,
                    CreatedAt = request.CreatedAt,
                    ApprovedBy = request.ApprovedBy,
                    ApproverName = request.Approver?.Name,
                    ApprovedAt = request.ApprovedAt,
                    ApprovalNotes = request.ApprovalNotes,
                    HoursRequested = request.HoursRequested,
                    PtoBalanceBefore = request.PtoBalanceBefore,
                    PtoBalanceAfter = request.PtoBalanceAfter
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error approving time off request {RequestId}", requestId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Cancel a request that is still waiting: one's own, or anybody's for who decides time off.
        /// </summary>
        [HttpDelete("{requestId}")]
        [Authorize(Policy = "timeoff-requests.cancel")]
        [ProducesResponseType(204)]
        [ProducesResponseType(403)]
        [ProducesResponseType(404)]
        [ProducesResponseType(409)]
        public async Task<IActionResult> CancelTimeOffRequest(string companyId, int requestId, [FromServices] IAuthorizationService authorization)
        {
            var actor = await _actingPerson.ResolveAsync(User, companyId);
            var mayDecide = (await authorization.AuthorizeAsync(User, "timeoff-requests.approve")).Succeeded;
            var result = await _decisions.CancelAsync(companyId, requestId, actor, mayDecide);
            if (result.Request != null) return NoContent();
            return result.StatusCode == 404 ? NotFound() : StatusCode(result.StatusCode, result.Error);
        }

        /// <summary>
        /// Take back an approval. The answer names the shifts that somebody else has by now.
        /// </summary>
        [HttpPost("{requestId}/undo")]
        [Authorize(Policy = "timeoff-requests.approve")]
        [ProducesResponseType(typeof(UndoTimeOffResultDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(409)]
        public async Task<ActionResult<UndoTimeOffResultDto>> UndoTimeOffRequest(string companyId, int requestId, [FromBody] UndoTimeOffRequestDto dto)
        {
            var actor = await _actingPerson.ResolveAsync(User, companyId);
            if (!actor.IsKnown) return StatusCode(403, "Your account is not linked to this company.");

            var undo = await _decisions.UndoAsync(companyId, requestId, dto.Reason, dto.Confirm, actor, HttpContext.SiteScope());
            if (undo.Request == null)
            {
                if (undo.StatusCode == 404) return NotFound();
                return StatusCode(undo.StatusCode, undo.Code == null ? undo.Error : new { code = undo.Code, message = undo.Error });
            }

            // The change is saved, so a notification that fails must not look like a failure.
            try
            {
                var (firstDay, lastDay) = await _decisions.CalendarDaysAsync(companyId, undo.Request.StartDate, undo.Request.EndDate);
                await _push.NotifyTimeOffUndoneAsync(companyId, undo.Request.PersonId, firstDay, lastDay);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send time-off notification for request {RequestId}", requestId);
            }

            return Ok(new UndoTimeOffResultDto
            {
                TimeOffRequestId = requestId,
                Status = undo.Request.Status,
                GivenAway = undo.GivenAway.Select(s => new GivenAwayShiftDto { Start = s.Start, PersonName = s.PersonName }).ToList()
            });
        }
    }
}
