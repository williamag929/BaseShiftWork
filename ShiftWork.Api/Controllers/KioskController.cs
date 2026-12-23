using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.RateLimiting;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.DTOs;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BCrypt.Net;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/kiosk")]
    public class KioskController : ControllerBase
    {
        private readonly IKioskService _kioskService;
        private readonly IConfiguration _configuration;
        private readonly ICompanySettingsService _companySettingsService;
        private readonly ILocationService _locationService;
        private readonly IBulletinService _bulletins;
        private readonly ISafetyService _safety;
        private readonly ILogger<KioskController> _logger;

        public KioskController(
            IKioskService kioskService,
            IConfiguration configuration,
            ICompanySettingsService companySettingsService,
            ILocationService locationService,
            IBulletinService bulletins,
            ISafetyService safety,
            ILogger<KioskController> logger)
        {
            _kioskService = kioskService;
            _configuration = configuration;
            _companySettingsService = companySettingsService;
            _locationService = locationService;
            _bulletins = bulletins;
            _safety = safety;
            _logger = logger;
        }

        /// <summary>
        /// Returns the company's default UI language for kiosk devices.
        /// Anonymous — exposes only the language tag, nothing sensitive.
        /// </summary>
        [HttpGet("{companyId}/language")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<ActionResult<object>> GetKioskLanguage(string companyId)
        {
            if (string.IsNullOrWhiteSpace(companyId))
                return BadRequest("companyId is required.");

            var settings = await _companySettingsService.GetSettingsByCompanyId(companyId);
            return Ok(new { defaultLanguage = settings?.DefaultLanguage ?? "en" });
        }

        [HttpGet("{companyId}/questions")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<ActionResult<IEnumerable<KioskQuestionDto>>> GetKioskQuestions(string companyId)
        {
            var questions = await _kioskService.GetActiveQuestionsAsync(companyId);
            return Ok(questions);
        }

        /// <summary>Exchanges a one-time code from the web for this tablet's own key.</summary>
        [HttpPost("activate")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.KioskActivate)]
        public async Task<ActionResult<KioskActivationDto>> Activate(
            [FromBody] KioskActivateRequest request, [FromServices] IKioskDeviceService devices)
        {
            var result = await devices.ActivateAsync(request.Code, request.ExpectedCompanyId);
            return result.Status switch
            {
                KioskActivationStatus.Ok => Ok(result.Activation),
                KioskActivationStatus.OtherCompany => Conflict(new { code = "activation_other_company", message = "This code belongs to another company." }),
                _ => NotFound(new { code = "activation_code_invalid", message = "The code is wrong, already used or expired." }),
            };
        }

        /// <summary>Answers to clock-out questions, sent by the phone app after a punch.</summary>
        [HttpPost("answers")]
        [LimitedKioskAnswers]
        public async Task<IActionResult> PostKioskAnswers(
            [FromBody] List<SubmitKioskAnswerDto> submitted, [FromServices] IKioskDeviceService devices)
        {
            if (submitted == null || !submitted.Any())
            {
                return BadRequest("Answers cannot be null or empty.");
            }

            var answers = submitted.Select(a => new KioskAnswer
            { ShiftEventId = a.ShiftEventId, KioskQuestionId = a.KioskQuestionId, AnswerText = a.AnswerText }).ToList();
            if (!await devices.AnswersBelongToCallerAsync(answers, User))
                return NotFound(new { message = "Punch or question not found." });

            await _kioskService.PostAnswersAsync(answers);

            return Ok();
        }

        /// <summary>
        /// Returns the active employee list for display on a kiosk device.
        /// No authentication required — only name, photo and shift status are returned.
        /// </summary>
        [HttpGet("{companyId}/employees")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<ActionResult<IEnumerable<KioskEmployeeDto>>> GetKioskEmployees(string companyId)
        {
            if (string.IsNullOrWhiteSpace(companyId))
                return BadRequest("companyId is required.");

            var employees = await _kioskService.GetKioskEmployeesAsync(companyId);
            return Ok(employees);
        }

        /// <summary>
        /// Returns the PIN/photo switches for the site a kiosk is enrolled to, and the company's public key,
        /// with which the tablet seals PINs.
        /// </summary>
        [HttpGet("{companyId}/config")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<ActionResult<KioskConfigDto>> GetKioskConfig(string companyId, [FromQuery] int locationId)
        {
            if (string.IsNullOrWhiteSpace(companyId))
                return BadRequest("companyId is required.");

            var config = await _kioskService.GetKioskConfigAsync(companyId, locationId);
            if (config == null)
                return NotFound(new { message = $"Location {locationId} not found in company {companyId}." });

            return Ok(config);
        }

        /// <summary>
        /// Returns active/inactive locations for kiosk setup.
        /// Anonymous endpoint so a new kiosk can enroll before authentication exists.
        /// </summary>
        [HttpGet("{companyId}/locations")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<ActionResult<IEnumerable<KioskLocationDto>>> GetKioskLocations(string companyId)
        {
            if (string.IsNullOrWhiteSpace(companyId))
                return BadRequest("companyId is required.");

            var locations = await _locationService.GetAll(companyId);
            var result = locations
                .Select(l => new KioskLocationDto
                {
                    LocationId = l.LocationId,
                    CompanyId = l.CompanyId,
                    Name = l.Name,
                    Address = l.Address,
                    IsActive = string.Equals(l.Status, "active", StringComparison.OrdinalIgnoreCase)
                })
                .ToList();

            return Ok(result);
        }

        /// <summary>
        /// Creates a clock-in or clock-out shift event from a kiosk device.
        /// Atomically persists the event and any associated kiosk answers.
        /// No authentication required — the person must belong to the specified company.
        /// </summary>
        [HttpPost("{companyId}/clock")]
        [KioskClockLimit]
        [AllowAnonymous]
        [RequireKioskKey]
        [KioskClockCaller]
        public async Task<ActionResult<KioskClockResponse>> ClockFromKiosk(string companyId, [FromBody] KioskClockRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (string.IsNullOrWhiteSpace(request.EventType) ||
                (request.EventType != "ClockIn" && request.EventType != "ClockOut"))
                return BadRequest(new { message = "EventType must be 'ClockIn' or 'ClockOut'." });

            var tablet = HttpContext?.Items[KioskKeyFilter.ActivatedTablet] as int?;
            request.FromActivatedTablet = tablet != null;
            // Only a tablet's own key tells tablets apart; a name in the body could be changed at every try.
            request.TabletId = tablet?.ToString(CultureInfo.InvariantCulture);

            try
            {
                var result = await _kioskService.ClockFromKioskAsync(companyId, request);
                return Ok(result);
            }
            catch (KioskPunchRejectedException ex) when (ex.RetryAfter is { } wait)
            {
                Response.Headers.RetryAfter = ((int)wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                return StatusCode(ex.StatusCode, new { code = "kiosk_try_later", message = ex.Message });
            }
            catch (KioskPunchRejectedException ex)
            {
                return StatusCode(ex.StatusCode, new { code = "kiosk_punch_refused", reason = ex.Reason, message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch
            {
                return StatusCode(500, "An error occurred while processing the clock event.");
            }
        }

        /// <summary>
        /// Returns up to 3 urgent unread bulletins and pending safety acknowledgments
        /// for the given employee immediately after a clock-out. Anonymous — personId
        /// is validated against the company, not via JWT.
        /// </summary>
        [HttpGet("{companyId}/post-clockout")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<ActionResult<PostClockoutDto>> GetPostClockout(
            string companyId,
            [FromQuery] int personId,
            [FromQuery] int? locationId = null)
        {
            try
            {
                // Urgent unread bulletins scoped to this location
                var unread = await _bulletins.GetUnreadAsync(companyId, personId);
                var urgent = unread
                    .Where(b => b.Priority == "Critical" || b.Type == "Urgent")
                    .Where(b => locationId == null || b.LocationId == null || b.LocationId == locationId)
                    .Take(3)
                    .Select(b => new KioskBulletinDto
                    {
                        BulletinId = b.BulletinId,
                        Title      = b.Title,
                        Content    = b.Content,
                        Priority   = b.Priority,
                        Type       = b.Type
                    })
                    .ToList();

                // Pending required safety acknowledgments
                var pendingSafety = await _safety.GetPendingForPersonAsync(companyId, personId);
                var safetyItems = pendingSafety
                    .Take(3)
                    .Select(s => new KioskSafetyDto
                    {
                        SafetyContentId        = s.SafetyContentId,
                        Title                  = s.Title,
                        Description            = s.Description,
                        TextContent            = s.TextContent,
                        Type                   = s.Type,
                        IsAcknowledgmentRequired = s.IsAcknowledgmentRequired
                    })
                    .ToList();

                return Ok(new PostClockoutDto
                {
                    UrgentBulletins = urgent,
                    PendingSafety   = safetyItems
                });
            }
            catch (Exception ex)
            {
                // This endpoint fails silently to the employee by design (Kiosk's 5s auto-advance
                // fallback), which is exactly why it needs server-side visibility — see
                // Docs/W6_DASHBOARDS_AND_ALERTS.md §5.
                AppMetrics.KioskInterstitialFailures.Add(1);
                _logger.LogError(ex, "Error getting post-clockout interstitial for Person {PersonId} at Company {CompanyId}", personId, companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Marks a bulletin as read by the given employee. Anonymous — used from kiosk after clock-out.
        /// </summary>
        [HttpPost("{companyId}/bulletins/{bulletinId:guid}/mark-read")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<IActionResult> MarkBulletinRead(string companyId, Guid bulletinId, [FromQuery] int personId)
        {
            try
            {
                await _bulletins.MarkAsReadAsync(bulletinId, companyId, personId);
                return Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking bulletin {BulletinId} read for Person {PersonId} at Company {CompanyId}", bulletinId, personId, companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Records a safety acknowledgment from a kiosk device. Anonymous — personId supplied in body.
        /// </summary>
        [HttpPost("{companyId}/safety/{safetyContentId:guid}/acknowledge")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<IActionResult> AcknowledgeSafety(
            string companyId,
            Guid safetyContentId,
            [FromQuery] int personId)
        {
            try
            {
                var success = await _safety.AcknowledgeAsync(safetyContentId, companyId, personId);
                return success ? Ok() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error acknowledging safety content {SafetyContentId} for Person {PersonId} at Company {CompanyId}", safetyContentId, personId, companyId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// Opens the admin menu of a tablet: only an activated tablet may ask, with its own key, and only the
        /// password the company set in the web opens it.
        /// </summary>
        [HttpPost("{companyId}/tablet-admin")]
        [AllowAnonymous]
        [RequireKioskKey]
        public async Task<IActionResult> OpenTabletAdmin(string companyId, [FromBody] AdminPasswordVerificationRequest request,
            [FromServices] IKioskAdminPasswordService passwords)
        {
            if (HttpContext.Items[KioskKeyFilter.ActivatedTablet] is not int tablet)
                return StatusCode(403, new { code = "kiosk_admin_needs_activation", message = "Activate this tablet first." });
            if (string.IsNullOrWhiteSpace(request?.Password))
                return BadRequest(new { message = "Password is required." });

            return AdminAnswer(await passwords.CheckAsync(companyId, request.Password, $"tablet:{tablet}"));
        }

        /// <summary>The same password, asked by the web's kiosk screen for a signed-in administrator.</summary>
        [HttpPost("{companyId}/verify-admin-password")]
        [Authorize(Policy = "kiosk.admin")]
        public async Task<IActionResult> VerifyAdminPassword(string companyId, [FromBody] AdminPasswordVerificationRequest request,
            [FromServices] IKioskAdminPasswordService passwords)
        {
            if (string.IsNullOrWhiteSpace(request?.Password))
                return BadRequest(new { verified = false, message = "Password is required." });

            return AdminAnswer(await passwords.CheckAsync(companyId, request.Password, UserClaims.GetUserId(User) ?? string.Empty));
        }

        private IActionResult AdminAnswer(KioskAdminCheck check) => check switch
        {
            KioskAdminCheck.Ok => Ok(new AdminPasswordResultDto(true, null)),
            KioskAdminCheck.NotSet => Ok(new AdminPasswordResultDto(false, "not_set")),
            KioskAdminCheck.TooMany => StatusCode(429, new AdminPasswordResultDto(false, "too_many")),
            _ => Ok(new AdminPasswordResultDto(false, "wrong")),
        };
    }
}
