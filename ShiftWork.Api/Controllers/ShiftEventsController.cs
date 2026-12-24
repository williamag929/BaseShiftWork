using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
     [Route("api/companies/{companyId}/shiftevents")]
    public class ShiftEventsController : ControllerBase
    {
        private readonly IShiftEventService _shiftEventService;
        private readonly ILogger<ShiftEventsController> _logger;
        private readonly IMapper _mapper;
        private readonly string _photoBucket;

        private readonly IPunchCallerService _callers;

        public ShiftEventsController(IShiftEventService shiftEventService, ILogger<ShiftEventsController> logger, IMapper mapper,
            IPunchCallerService callers, IConfiguration? configuration = null)
        {
            _callers = callers;
            _photoBucket = configuration == null ? PhotoFile.DefaultBucket : PhotoFile.Bucket(configuration);
            _shiftEventService = shiftEventService;
            _logger = logger;
            _mapper = mapper;
        }

        // A session that names its person is the employee app's: its clock is not a manager typing.
        private bool IsOwnPhonePunch(ShiftEventDto dto) =>
            int.TryParse(User.FindFirstValue("personId"), out var callerPersonId) && callerPersonId == dto.PersonId;

        private static bool IsClockPunch(ShiftEventDto dto) =>
            PunchTypes.Normalize(dto.EventType) is PunchTypes.ClockIn or PunchTypes.ClockOut;

        private static bool IsLeave(string? eventType) =>
            string.Equals(eventType?.Trim(), "sick", StringComparison.OrdinalIgnoreCase)
            || string.Equals(eventType?.Trim(), "timeoff", StringComparison.OrdinalIgnoreCase);

        private static bool IsBreakPunch(ShiftEventDto dto) =>
            PunchTypes.Normalize(dto.EventType) is PunchTypes.BreakStart or PunchTypes.BreakEnd;

        [HttpPost]
        [Authorize(Policy = "shift-events.create")]
        [PhonePunchLimit]
        [ProducesResponseType(typeof(ShiftEventDto), 201)]
        [ProducesResponseType(400)]
        [ProducesResponseType(403)]
        [ProducesResponseType(409)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ShiftEventDto>> CreateShiftEvent(string companyId,[FromBody] ShiftEventDto shiftEventDto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            // The route decides the tenant; a body CompanyId can never point at another company.
            shiftEventDto.CompanyId = companyId;

            try
            {
                var caller = await _callers.ResolveAsync(User, companyId);
                var own = caller.PersonId == shiftEventDto.PersonId;
                if (!caller.MayCorrect)
                {
                    if (!own)
                    {
                        return StatusCode(403, new { code = "other_person", message = "You can only record your own times." });
                    }
                    // Sickness and time off empty a shift, so the office records them; a person asks with a time-off request.
                    if (IsLeave(shiftEventDto.EventType))
                    {
                        return StatusCode(403, new { code = "no_permission", message = "Ask your manager to record this." });
                    }
                    shiftEventDto.EventObject = PunchMarks.Remove(shiftEventDto.EventObject);
                    shiftEventDto.GeofenceStatus = null;
                    shiftEventDto.GeofenceDistanceMeters = null;
                    shiftEventDto.GeofenceReviewedAt = null;
                    shiftEventDto.GeofenceReviewedByPersonId = null;
                }

                // As on the phone's own route: only a photo uploaded here is kept, also with a refused punch.
                if (own && !PhotoLinks.IsOurs(shiftEventDto.PhotoUrl, _photoBucket)) shiftEventDto.PhotoUrl = null;

                // What somebody who may correct types for a past day is marked as such, and may be old.
                var correction = caller.MayCorrect && PunchMarks.Read(shiftEventDto.EventObject).Manual;
                var isClock = IsClockPunch(shiftEventDto);
                if (!correction && (isClock || IsBreakPunch(shiftEventDto))
                    && await _shiftEventService.IsInactiveAsync(companyId, shiftEventDto.PersonId))
                {
                    return await HoldAsync(shiftEventDto, "inactive",
                        StatusCode(403, new { code = "punch_refused", message = "This punch was not accepted. The office has it." }));
                }

                // Older app builds punch here. Their clock is trusted no further than a tablet's.
                var typedByAManager = caller.MayCorrect && (!IsOwnPhonePunch(shiftEventDto) || correction);
                // A break counts from the time it says, so one not made just now is for the office to look at.
                if (!caller.MayCorrect && IsBreakPunch(shiftEventDto) && shiftEventDto.EventDate != default)
                {
                    var age = DateTime.UtcNow - PunchTime.Utc(shiftEventDto.EventDate);
                    if (age.Duration() > PunchTime.KeptAfter)
                    {
                        return await HoldAsync(shiftEventDto,
                            age < TimeSpan.Zero ? "future" : age > PunchTime.MaxPunchAge ? "too_old" : "break_late",
                            BadRequest(new { code = "EVENT_DATE_INVALID", message = "A break is recorded when it is taken." }));
                    }
                }

                if (!typedByAManager && isClock && shiftEventDto.EventDate != default)
                {
                    try
                    {
                        PunchTime.Resolve(shiftEventDto.EventDate, DateTime.UtcNow);
                    }
                    catch (ArgumentException ex)
                    {
                        return await HoldAsync(shiftEventDto,
                            PunchTime.Utc(shiftEventDto.EventDate) > DateTime.UtcNow ? "future" : "too_old",
                            BadRequest(new { code = "EVENT_DATE_INVALID", message = ex.Message }));
                    }
                }

                if (own && !correction)
                {
                    await _shiftEventService.EnsureNfcNotRequiredAsync(shiftEventDto);
                }

                var createdShiftEvent = await _shiftEventService.CreateShiftEventAsync(shiftEventDto);
                var createdShiftEventDto = _mapper.Map<ShiftEventDto>(createdShiftEvent);
                _logger.LogInformation("Shift event created: {EventLogId} PersonId={PersonId} Type={EventType}", createdShiftEventDto.EventLogId, createdShiftEventDto.PersonId, createdShiftEventDto.EventType);
                return CreatedAtAction(nameof(GetShiftEvent), new { companyId, eventLogId = createdShiftEventDto.EventLogId }, createdShiftEventDto);
                //return CreatedAtAction(nameof(GetShiftEvent), new { id = createdShiftEventDto.EventLogId }, createdShiftEventDto);
            }
            catch (NfcRequiredException ex)
            {
                return StatusCode(403, new { code = NfcRequiredException.Code, message = ex.Message });
            }
            catch (PersonNotInCompanyException ex)
            {
                _logger.LogWarning(ex, "Rejected shift event for person {PersonId} in company {CompanyId}", shiftEventDto.PersonId, companyId);
                return NotFound(new { message = "Person not found in this company." });
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Idempotency conflict creating shift event for person {PersonId}", shiftEventDto.PersonId);
                return Conflict(new { message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                // The same punch twice at once: the second is told it is in, not that the server failed.
                var stored = await _shiftEventService.GetShiftEventByIdAsync(companyId, shiftEventDto.EventLogId);
                if (stored != null && stored.PersonId == shiftEventDto.PersonId)
                {
                    return Conflict(new { message = "This punch is already recorded." });
                }
                _logger.LogError(ex, "Error creating shift event");
                return StatusCode(500, "An internal server error occurred.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating shift event");
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        private async Task<ActionResult> HoldAsync(ShiftEventDto punch, string reason, ActionResult answer) =>
            await _shiftEventService.HoldRefusedPhonePunchAsync(punch, reason)
                ? answer
                : StatusCode(429, new { code = "punch_try_later", message = "Too many punches at once. It will be sent again." });

        [HttpGet("{eventLogId}")]
        [Authorize(Policy = "shift-events.read")]
        [ProducesResponseType(typeof(ShiftEventDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ShiftEventDto>> GetShiftEvent(string companyId,Guid eventLogId)
        {
            try
            {
                var shiftEvent = await _shiftEventService.GetShiftEventByIdAsync(companyId, eventLogId);
                if (shiftEvent == null)
                {
                    return NotFound();
                }
                var shiftEventDto = _mapper.Map<ShiftEventDto>(shiftEvent);
                return Ok(shiftEventDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error getting shift event with id {eventLogId}");
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpGet("person/{personId}")]
        [Authorize(Policy = "shift-events.read")]
        [ProducesResponseType(typeof(IEnumerable<ShiftEventDto>), 200)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<ShiftEventDto>>> GetShiftEventsByPersonId(string companyId, int personId)
        {
            try
            {
                var shiftEvents = await _shiftEventService.GetShiftEventsByPersonIdAsync(companyId, personId);
                var shiftEventDtos = _mapper.Map<IEnumerable<ShiftEventDto>>(shiftEvents);
                return Ok(shiftEventDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error getting shift events for person with id {personId}");
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpGet]
        [Authorize(Policy = "shift-events.read")]
        [ProducesResponseType(typeof(IEnumerable<ShiftEventDto>), 200)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<ShiftEventDto>>> GetShiftEventsByCompanyId(string companyId)
        {
            try
            {
                var shiftEvents = await _shiftEventService.GetShiftEventsByCompanyIdAsync(companyId);
                var shiftEventDtos = _mapper.Map<IEnumerable<ShiftEventDto>>(shiftEvents);
                return Ok(shiftEventDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error getting shift events for company with id {companyId}");
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpGet("eventtype/{eventType}")]
        [Authorize(Policy = "shift-events.read")]
        [ProducesResponseType(typeof(IEnumerable<ShiftEventDto>), 200)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<ShiftEventDto>>> GetShiftEventsByEventType(string companyId, string eventType)
        {
            try
            {
                var shiftEvents = await _shiftEventService.GetShiftEventsByEventTypeAsync(companyId, eventType);
                var shiftEventDtos = _mapper.Map<IEnumerable<ShiftEventDto>>(shiftEvents);
                return Ok(shiftEventDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error getting shift events with event type {eventType}");
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpPut("{eventLogId}")]
        [Authorize(Policy = "shift-events.update")]
        [ProducesResponseType(typeof(ShiftEventDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ShiftEventDto>> UpdateShiftEvent(string companyId, Guid eventLogId, [FromBody] ShiftEventDto shiftEventDto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                shiftEventDto.CompanyId = companyId;
                var updated = await _shiftEventService.UpdateShiftEventAsync(companyId, eventLogId, shiftEventDto);
                if (updated == null)
                {
                    return NotFound();
                }
                return Ok(_mapper.Map<ShiftEventDto>(updated));
            }
            catch (PersonNotInCompanyException ex)
            {
                _logger.LogWarning(ex, "Rejected change of shift event {EventLogId} in company {CompanyId}", eventLogId, companyId);
                return NotFound(new { message = "Person not found in this company." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating shift event {EventLogId}", eventLogId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Marks a geofence-flagged clock event as reviewed by a manager. Does not change the event's
        /// GeofenceStatus (still "Outside") — only records that it was looked at.
        /// </summary>
        [HttpPatch("{eventLogId}/review-geofence")]
        [Authorize(Policy = "shift-events.geofence-flags.review")]
        [ProducesResponseType(typeof(ShiftEventDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ShiftEventDto>> ReviewGeofenceFlag(string companyId, Guid eventLogId, [FromQuery] int? reviewerPersonId = null)
        {
            try
            {
                var updated = await _shiftEventService.ReviewGeofenceFlagAsync(companyId, eventLogId, reviewerPersonId);
                if (updated == null)
                {
                    return NotFound();
                }
                return Ok(_mapper.Map<ShiftEventDto>(updated));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reviewing geofence flag for shift event {EventLogId}", eventLogId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpDelete("{eventLogId}")]
        [Authorize(Policy = "shift-events.delete")]
        [ProducesResponseType(204)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> DeleteShiftEvent(string companyId, Guid eventLogId)
        {
            try
            {
                var deleted = await _shiftEventService.DeleteShiftEventAsync(companyId, eventLogId);
                if (!deleted)
                {
                    return NotFound();
                }
                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting shift event {EventLogId}", eventLogId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }
    }
}
