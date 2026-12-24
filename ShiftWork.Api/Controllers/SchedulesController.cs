using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    //todo: consider using a service for schedule management to encapsulate business logic and data access
    //todo: consider adding endpoints for generating schedules, updating assignments, etc.
    //todo: consider add pagination and filtering options for schedules
    //todo: consider add option to aprove or reject schedules
    //todo: cosider add webhooks or notifications for schedule changes like a interceptor to use with different clients

    /// <summary>
    /// API controller for managing schedules.
    /// </summary>
    [ApiController]
    [Route("api/companies/{companyId}/[controller]")]
    public class SchedulesController : ControllerBase
    {
        private readonly IScheduleService _scheduleService;
        private readonly ILocationService _locationService;
        private readonly ICompanySettingsService _settingsService;
        private readonly IScheduleValidationService _validationService;
        private readonly IMapper _mapper;
        private readonly IMemoryCache _memoryCache;
        private readonly ILogger<SchedulesController> _logger;
        private readonly ShiftNotices _notices;
        private readonly ISeatRuleService _seats;
        private readonly ICompanyBoundsService _bounds;
        private readonly IShiftLockService _locks;

        /// <summary>
        /// Initializes a new instance of the <see cref="SchedulesController"/> class.
        /// </summary>
        public SchedulesController(IScheduleService scheduleService, ILocationService locationService, ICompanySettingsService settingsService, IScheduleValidationService validationService, IMapper mapper, IMemoryCache memoryCache, ILogger<SchedulesController> logger, ShiftNotices notices, ISeatRuleService seats, ICompanyBoundsService bounds, IShiftLockService locks)
        {
            _scheduleService = scheduleService ?? throw new ArgumentNullException(nameof(scheduleService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
            _validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
            _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
            _memoryCache = memoryCache ?? throw new ArgumentNullException(nameof(memoryCache));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _notices = notices ?? throw new ArgumentNullException(nameof(notices));
            _seats = seats ?? throw new ArgumentNullException(nameof(seats));
            _bounds = bounds ?? throw new ArgumentNullException(nameof(bounds));
            _locks = locks ?? throw new ArgumentNullException(nameof(locks));
        }

        private BadRequestObjectResult NotInTheCompany() =>
            BadRequest(new { code = "not_in_company", message = "That person or site is not in this company." });

        private BadRequestObjectResult NotAtTheSite() =>
            BadRequest(new { code = "not_in_company", message = "That area is not one of this site." });

        private ConflictObjectResult Refused(string code) => Conflict(new { code, message = ShiftChangeRules.Message(code) });

        private BadRequestObjectResult Empty() =>
            BadRequest(new { code = ShiftChangeRules.EmptyShift, message = ShiftChangeRules.Message(ShiftChangeRules.EmptyShift) });

        private Task<string?> RefusalAsync(string companyId, Schedule? stored, Schedule? incoming) =>
            ShiftChangeRules.RefusalAsync(_seats, _locks, companyId, stored, incoming);

        private string SignedIn(string companyId) => UserClaims.EmailFor(User, companyId) ?? UserClaims.GetUserId(User) ?? "unknown";

        private static Schedule Voided(Schedule shift) => new()
        {
            CompanyId = shift.CompanyId, PersonId = shift.PersonId, LocationId = shift.LocationId,
            StartDate = shift.StartDate, EndDate = shift.EndDate, Status = "void",
        };

        /// <summary>
        /// Retrieves all schedules for a company.
        /// </summary>
        [HttpGet]
        [Authorize(Policy = "schedules.read")]
        [ProducesResponseType(typeof(IEnumerable<ScheduleDto>), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<ScheduleDto>>> GetSchedules(string companyId)
        {
            try
            {
                var cacheKey = $"schedules_{companyId}";
                if (!_memoryCache.TryGetValue(cacheKey, out IEnumerable<Schedule> schedules))
                {
                    _logger.LogInformation("Cache miss for schedules in company {CompanyId}", companyId);
                    schedules = await _scheduleService.GetAll(companyId);

                    if (schedules == null || !schedules.Any())
                    {
                        return NotFound($"No schedules found for company {companyId}.");
                    }

                    var cacheEntryOptions = new MemoryCacheEntryOptions().SetSlidingExpiration(TimeSpan.FromMinutes(5));
                    _memoryCache.Set(cacheKey, schedules, cacheEntryOptions);
                }
                else
                {
                    _logger.LogInformation("Cache hit for schedules in company {CompanyId}", companyId);
                }

                return Ok(_mapper.Map<IEnumerable<ScheduleDto>>(schedules));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving schedules for company {CompanyId}.", companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Retrieves schedules for a company with pagination and optional filters.
        /// </summary>
        [HttpGet("paged")]
        [Authorize(Policy = "schedules.read")]
        [ProducesResponseType(typeof(PagedResultDto<ScheduleDto>), 200)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<PagedResultDto<ScheduleDto>>> GetSchedulesPaged(
            string companyId,
            [FromQuery] int? personId,
            [FromQuery] int? locationId,
            [FromQuery] string? startDate,
            [FromQuery] string? endDate,
            [FromQuery] string? searchQuery,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 200,
            [FromQuery] bool includeVoided = false)
        {
            try
            {
                if (page < 1) page = 1;
                if (pageSize < 1) pageSize = 200;
                if (pageSize > 1000) pageSize = 1000;

                DateTime? startDateTime = null;
                if (!string.IsNullOrEmpty(startDate) && DateTime.TryParse(startDate, out var parsedStartDate))
                {
                    startDateTime = parsedStartDate;
                }

                DateTime? endDateTime = null;
                if (!string.IsNullOrEmpty(endDate) && DateTime.TryParse(endDate, out var parsedEndDate))
                {
                    endDateTime = parsedEndDate;
                }

                var (items, totalCount) = await _scheduleService.GetSchedulesPaged(
                    companyId,
                    personId,
                    locationId,
                    startDateTime,
                    endDateTime,
                    searchQuery,
                    page,
                    pageSize,
                    includeVoided);

                var result = new PagedResultDto<ScheduleDto>
                {
                    Items = _mapper.Map<IEnumerable<ScheduleDto>>(items),
                    TotalCount = totalCount,
                    Page = page,
                    PageSize = pageSize
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving paged schedules for company {CompanyId}.", companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Retrieves a specific schedule by its ID.
        /// </summary>
        [HttpGet("{scheduleId}")]
        [Authorize(Policy = "schedules.read")]
        [ProducesResponseType(typeof(ScheduleDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ScheduleDto>> GetSchedule(string companyId, int scheduleId)
        {
            try
            {
                var cacheKey = $"schedule_{companyId}_{scheduleId}";
                if (!_memoryCache.TryGetValue(cacheKey, out Schedule schedule))
                {
                    _logger.LogInformation("Cache miss for schedule {ScheduleId} in company {CompanyId}", scheduleId, companyId);
                    schedule = await _scheduleService.Get(companyId, scheduleId);

                    if (schedule == null)
                    {
                        return NotFound($"Schedule with ID {scheduleId} not found.");
                    }

                    var cacheEntryOptions = new MemoryCacheEntryOptions().SetSlidingExpiration(TimeSpan.FromMinutes(5));
                    _memoryCache.Set(cacheKey, schedule, cacheEntryOptions);
                }
                else
                {
                    _logger.LogInformation("Cache hit for schedule {ScheduleId} in company {CompanyId}", scheduleId, companyId);
                }

                return Ok(_mapper.Map<ScheduleDto>(schedule));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving schedule {ScheduleId} for company {CompanyId}.", scheduleId, companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Creates a new schedule.
        /// </summary>
        [HttpPost]
        [Authorize(Policy = "schedules.create")]
        [ProducesResponseType(typeof(ScheduleDto), 201)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ScheduleDto>> PostSchedule(string companyId, [FromBody] ScheduleDto scheduleDto, [FromQuery] bool acceptWarnings = false, [FromQuery] bool tell = true)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var location = await _locationService.Get(companyId, scheduleDto.LocationId);
                if (location == null)
                {
                    return BadRequest($"Location with ID {scheduleDto.LocationId} not found.");
                }

                var settings = await _settingsService.GetOrCreateSettings(companyId);

                var schedule = _mapper.Map<Schedule>(scheduleDto);
                schedule.CompanyId = companyId;
                schedule.TimeZone = location.TimeZone;
                schedule.Type = "Shift"; // Default type, can be customized later

                if (!await _bounds.HoldsAsync(companyId, scheduleDto.PersonId, scheduleDto.LocationId))
                {
                    return NotInTheCompany();
                }

                if (!await _bounds.HoldsAreaAsync(companyId, schedule.AreaId, schedule.LocationId))
                {
                    return NotAtTheSite();
                }

                if (settings.AutoApproveShifts)
                {
                    if (string.IsNullOrWhiteSpace(schedule.Status) || schedule.Status.Equals("unpublished", StringComparison.OrdinalIgnoreCase))
                    {
                        schedule.Status = "Published";
                    }
                }
                if (schedule.StartDate == schedule.EndDate)
                {
                    return Empty();
                }
                if (await RefusalAsync(companyId, null, schedule) is { } refusal)
                {
                    return Refused(refusal);
                }

                var validation = await _validationService.ValidateSchedule(companyId, schedule, scheduleDto.PersonId);
                if (validation.Errors.Any() || (validation.Warnings.Any() && !acceptWarnings))
                {
                    return BadRequest(new { errors = validation.Errors, warnings = validation.Warnings });
                }

                schedule.CreatedBy = SignedIn(companyId);
                schedule.CreatedAt = DateTime.UtcNow;
                schedule.UpdatedBy = null;
                schedule.UpdatedAt = null;
                var voided = string.Equals(schedule.Status, "void", StringComparison.OrdinalIgnoreCase);
                schedule.VoidedBy = voided ? SignedIn(companyId) : null;
                schedule.VoidedAt = voided ? DateTime.UtcNow : null;
                var createdSchedule = await _scheduleService.Add(schedule, tell);

                if (createdSchedule == null)
                {
                    return BadRequest("Failed to create schedule.");
                }

                _memoryCache.Remove($"schedules_{companyId}");
                var createdScheduleDto = _mapper.Map<ScheduleDto>(createdSchedule);

                return CreatedAtAction(nameof(GetSchedule), new { companyId, scheduleId = createdSchedule.ScheduleId }, createdScheduleDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating schedule for company {CompanyId}.", companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Updates an existing schedule.
        /// </summary>
        [HttpPut("{scheduleId}")]
        [Authorize(Policy = "schedules.update")]
        [ProducesResponseType(204)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> PutSchedule(string companyId, int scheduleId, [FromBody] ScheduleDto scheduleDto, [FromQuery] bool acceptWarnings = false, [FromQuery] bool tell = true)
        {
            if (scheduleId != scheduleDto.ScheduleId)
            {
                return BadRequest("Schedule ID mismatch.");
            }

            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var settings = await _settingsService.GetOrCreateSettings(companyId);
                var schedule = _mapper.Map<Schedule>(scheduleDto);
                schedule.CompanyId = companyId;

                if (!await _bounds.HoldsAsync(companyId, scheduleDto.PersonId, scheduleDto.LocationId))
                {
                    return NotInTheCompany();
                }

                var existingSchedule = await _scheduleService.Get(companyId, scheduleId);
                if (existingSchedule == null)
                {
                    return NotFound($"Schedule with ID {scheduleId} not found.");
                }

                // Like the working-time rules, not asked again of what stays as it is saved.
                if ((schedule.AreaId != existingSchedule.AreaId || schedule.LocationId != existingSchedule.LocationId)
                    && !await _bounds.HoldsAreaAsync(companyId, schedule.AreaId, schedule.LocationId))
                {
                    return NotAtTheSite();
                }

                if (settings.AutoApproveShifts)
                {
                    if (string.IsNullOrWhiteSpace(schedule.Status) || schedule.Status.Equals("unpublished", StringComparison.OrdinalIgnoreCase))
                    {
                        schedule.Status = "Published";
                    }
                }
                // History is said first: a shift that is locked says so, not which rule the change would break.
                if (await RefusalAsync(companyId, existingSchedule, schedule) is { } refusal)
                {
                    return Refused(refusal);
                }

                // A note or a publish is not held up by what the saved row already breaks.
                // A voided shift that comes back is new work for the calendar, whatever it says.
                var wasVoid = string.Equals(existingSchedule.Status, "void", StringComparison.OrdinalIgnoreCase);
                var isVoid = string.Equals(schedule.Status, "void", StringComparison.OrdinalIgnoreCase);
                if ((wasVoid && !isVoid) || !ShiftChangeRules.SameWork(existingSchedule, schedule))
                {
                    if (schedule.StartDate == schedule.EndDate)
                    {
                        return Empty();
                    }
                    var validation = await _validationService.ValidateSchedule(companyId, schedule, scheduleDto.PersonId, scheduleId);
                    if (validation.Errors.Any() || (validation.Warnings.Any() && !acceptWarnings))
                    {
                        return BadRequest(new { errors = validation.Errors, warnings = validation.Warnings });
                    }
                }
                schedule.CreatedBy = existingSchedule.CreatedBy;
                schedule.CreatedAt = existingSchedule.CreatedAt;
                schedule.UpdatedBy = SignedIn(companyId);
                schedule.UpdatedAt = DateTime.UtcNow;
                schedule.VoidedBy = !isVoid ? null : wasVoid ? existingSchedule.VoidedBy : SignedIn(companyId);
                schedule.VoidedAt = !isVoid ? null : wasVoid ? existingSchedule.VoidedAt : DateTime.UtcNow;
                var updatedSchedule = await _scheduleService.Update(schedule, tell);

                if (updatedSchedule == null)
                {
                    return NotFound($"Schedule with ID {scheduleId} not found.");
                }

                _memoryCache.Remove($"schedules_{companyId}");
                _memoryCache.Remove($"schedule_{companyId}_{scheduleId}");

                return Ok(_mapper.Map<ScheduleDto>(updatedSchedule));
            }
            catch (ShiftMovedException)
            {
                return Conflict(new { code = "shift_changed", message = ReplacementService.ShiftChanged });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating schedule {ScheduleId} for company {CompanyId}.", scheduleId, companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Deletes a schedule by its ID.
        /// </summary>
        [HttpDelete("{scheduleId}")]
        [Authorize(Policy = "schedules.delete")]
        [ProducesResponseType(204)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> DeleteSchedule(string companyId, int scheduleId, [FromQuery] bool tell = true)
        {
            try
            {
                var shift = await _scheduleService.Get(companyId, scheduleId);
                if (shift != null && await RefusalAsync(companyId, shift, null) is { } refusal)
                {
                    return Refused(refusal);
                }
                if (shift != null && await ShiftChangeRules.WouldTakeWorkAlongAsync(_locks, companyId, await _scheduleService.PartsOf(companyId, scheduleId)))
                {
                    return Refused(ShiftChangeRules.ShiftHasParts);
                }
                var isDeleted = await _scheduleService.Delete(companyId, scheduleId, tell);
                if (!isDeleted)
                {
                    return NotFound($"Schedule with ID {scheduleId} not found.");
                }

                _memoryCache.Remove($"schedules_{companyId}");
                _memoryCache.Remove($"schedule_{companyId}_{scheduleId}");

                return NoContent();
            }
            catch (ShiftMovedException)
            {
                return Conflict(new { code = "shift_changed", message = ReplacementService.ShiftChanged });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting schedule {ScheduleId} for company {CompanyId}.", scheduleId, companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Voids a schedule (soft delete). The schedule is kept for audit but hidden from normal queries.
        /// </summary>
        [HttpPost("{scheduleId}/void")]
        [Authorize(Policy = "schedules.update")]
        [ProducesResponseType(typeof(ScheduleDto), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<ScheduleDto>> VoidSchedule(string companyId, int scheduleId, [FromQuery] bool tell = true)
        {
            try
            {
                var userIdentifier = SignedIn(companyId);
                var shift = await _scheduleService.Get(companyId, scheduleId);
                if (shift != null && await RefusalAsync(companyId, shift, Voided(shift)) is { } refusal)
                {
                    return Refused(refusal);
                }
                var schedule = await _scheduleService.VoidSchedule(companyId, scheduleId, userIdentifier, tell);
                if (schedule == null)
                {
                    return NotFound($"Schedule with ID {scheduleId} not found.");
                }

                _memoryCache.Remove($"schedules_{companyId}");
                _memoryCache.Remove($"schedule_{companyId}_{scheduleId}");

                _logger.LogInformation("Schedule {ScheduleId} voided by {VoidedBy} for company {CompanyId}.", scheduleId, userIdentifier, companyId);

                return Ok(_mapper.Map<ScheduleDto>(schedule));
            }
            catch (ShiftMovedException)
            {
                return Conflict(new { code = "shift_changed", message = ReplacementService.ShiftChanged });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error voiding schedule {ScheduleId} for company {CompanyId}.", scheduleId, companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

/*
        [HttpPost("generate")]
        public async Task<ActionResult<ScheduleDto>> GenerateSchedule(string companyId, [FromBody] ScheduleDto parameters)
        {
            try {
                var schedule = await _scheduleService.Add(parameters);
                // ... handle the result, possibly mapping to a DTO and returning CreatedAtAction
                return Ok(_mapper.Map<ScheduleDto>(schedule));  // Placeholder
            } catch (Exception ex) {
                _logger.LogError(ex, "Error generating schedule for company {CompanyId}.", companyId);
                return StatusCode(500, "Schedule generation failed.");
            }
        }

        [HttpPut("{scheduleId}/assignments")]
        public async Task<IActionResult> UpdateScheduleAssignments(string companyId, int scheduleId, [FromBody] ScheduleAssignmentChanges assignments) {
            try {
                var updatedSchedule = await _scheduleService.UpdateScheduleAssignments(scheduleId, assignments);
                if (updatedSchedule == null) {
                    return NotFound($"Schedule with ID {scheduleId} not found.");
                }
                // ... handle the result, possibly invalidating cache, etc.
                return NoContent();
            } catch (Exception ex) {
                _logger.LogError(ex, "Error updating schedule assignments for schedule {ScheduleId} in company {CompanyId}.", scheduleId, companyId);
                return StatusCode(500, "Failed to update schedule assignments.");
            }
        }
        */

        /// <summary>
        /// Searches for schedules based on various criteria.
        /// </summary>
        [HttpGet("search")]
        [Authorize(Policy = "schedules.read")]
        [ProducesResponseType(typeof(IEnumerable<ScheduleDto>), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<ScheduleDetailDto>>> SearchSchedules(string companyId, [FromQuery] int? personId, [FromQuery] int? locationId, [FromQuery] string? startDate, [FromQuery] string? endDate, [FromQuery] string? searchQuery)
        {
            try
            {
                DateTime? startDateTime = null;
                if (!string.IsNullOrEmpty(startDate) && DateTime.TryParse(startDate, out var parsedStartDate))
                {
                    startDateTime = parsedStartDate;
                }

                DateTime? endDateTime = null;
                if (!string.IsNullOrEmpty(endDate) && DateTime.TryParse(endDate, out var parsedEndDate))
                {
                    endDateTime = parsedEndDate;
                }

                var cacheKey = $"schedules_search_{companyId}_{personId}_{locationId}_{startDate}_{endDate}_{searchQuery}";
                if (!_memoryCache.TryGetValue(cacheKey, out IEnumerable<Schedule> schedules))
                {
                    _logger.LogInformation("Cache miss for schedule search in company {CompanyId}", companyId);

                    schedules = await _scheduleService.GetSchedules(companyId, personId, locationId, startDateTime, endDateTime, searchQuery);

                    if (schedules == null || !schedules.Any())
                    {
                        return NotFound($"No schedules found for the given criteria in company {companyId}.");
                    }

                   // var cacheEntryOptions = new MemoryCacheEntryOptions().SetSlidingExpiration(TimeSpan.FromMinutes(5));
                   // _memoryCache.Set(cacheKey, schedules, cacheEntryOptions);
                }
                else
                {
                    _logger.LogInformation("Cache hit for schedule search in company {CompanyId}", companyId);
                }

                return Ok(_mapper.Map<IEnumerable<ScheduleDetailDto>>(schedules));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error searching schedules for company {CompanyId}.", companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }
    }
}