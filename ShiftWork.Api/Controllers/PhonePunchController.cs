using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;
using System.Security.Claims;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}/phone-punch")]
    public class PhonePunchController : ControllerBase
    {
        private readonly IPhonePunchService _punches;
        private readonly IPunchCallerService _callers;

        private readonly IAuthorizationService _authorization;

        public PhonePunchController(IPhonePunchService punches, IAuthorizationService authorization, IPunchCallerService callers)
        {
            _callers = callers;
            _punches = punches;
            _authorization = authorization;
        }

        /// <summary>Records a punch the phone app kept, with the time of the tap. Safe to send again.</summary>
        [HttpPost]
        [Authorize]
        [PhonePunchLimit]
        [ProducesResponseType(typeof(PhonePunchResponse), 200)]
        [ProducesResponseType(403)]
        [ProducesResponseType(404)]
        public async Task<ActionResult<PhonePunchResponse>> Punch(string companyId, [FromBody] PhonePunchRequest request)
        {
            // An inactive account has no claims for the company; it is still identified, so its punch can be kept for the office.
            var found = int.TryParse(User.FindFirstValue("personId"), out var claimed) ? claimed
                : UserClaims.AccountId(User) == null ? null : (await _callers.ResolveAsync(User, companyId)).PersonId;
            if (found is not { } personId)
            {
                return StatusCode(403, new { code = "NOT_AN_EMPLOYEE", message = "Sign in with the Loqzen app to clock in." });
            }
            if (request.PersonId != personId)
            {
                return StatusCode(403, new { code = "other_person", message = "This punch belongs to another person." });
            }

            // Without the permission the punch is not counted, but it is not thrown away either.
            var allowed = (await _authorization.AuthorizeAsync(User, "shift-events.create")).Succeeded;
            try
            {
                return Ok(await _punches.PunchAsync(companyId, personId, request, allowed));
            }
            catch (PhonePunchRejectedException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, message = ex.Message });
            }
        }
    }
}
