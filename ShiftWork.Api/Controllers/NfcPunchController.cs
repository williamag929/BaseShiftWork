using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.Authorization;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}/nfc-punch")]
    public class NfcPunchController : ControllerBase
    {
        private readonly INfcPunchService _nfcPunchService;
        private readonly ILogger<NfcPunchController> _logger;
        private readonly IPunchCallerService _callers;

        private readonly IAuthorizationService _authorization;

        public NfcPunchController(INfcPunchService nfcPunchService, ILogger<NfcPunchController> logger, IAuthorizationService authorization,
            IPunchCallerService callers)
        {
            _callers = callers;
            _authorization = authorization;
            _nfcPunchService = nfcPunchService;
            _logger = logger;
        }

        /// <summary>Clocks the signed-in employee in or out at the site whose NFC tag they tapped.</summary>
        [HttpPost]
        [Authorize]
        [PhonePunchLimit]
        [ProducesResponseType(typeof(NfcPunchResponse), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(403)]
        [ProducesResponseType(404)]
        [ProducesResponseType(409)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<NfcPunchResponse>> Punch(string companyId, [FromBody] NfcPunchRequest request)
        {
            // Only the Mobile app's API JWT identifies an employee (personId claim).
            // An inactive account has no claims for the company; it is still identified, so its punch can be kept for the office.
            var found = int.TryParse(User.FindFirstValue("personId"), out var claimed) ? claimed
                : UserClaims.AccountId(User) == null ? null : (await _callers.ResolveAsync(User, companyId)).PersonId;
            if (found is not { } personId)
            {
                return StatusCode(403, new { code = "NOT_AN_EMPLOYEE", message = "Sign in with the Loqzen app to use NFC tags." });
            }

            if (request.PersonId is { } owner && owner != personId)
            {
                return StatusCode(403, new { code = "other_person", message = "This tap belongs to another person." });
            }

            var allowed = (await _authorization.AuthorizeAsync(User, "shift-events.create")).Succeeded;
            try
            {
                var result = await _nfcPunchService.PunchAsync(companyId, personId, request, allowed);
                _logger.LogInformation(
                    "Phone NFC punch {EventLogId} PersonId={PersonId} LocationId={LocationId} Type={EventType} Geofence={GeofenceStatus} Repeated={Repeated}",
                    result.EventLogId, personId, result.LocationId, result.EventType, result.GeofenceStatus, result.Repeated);
                return Ok(result);
            }
            catch (NfcPunchRejectedException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error recording NFC punch for person {PersonId}", personId);
                return StatusCode(500, new { code = "SERVER_ERROR", message = "An internal server error occurred." });
            }
        }
    }
}
