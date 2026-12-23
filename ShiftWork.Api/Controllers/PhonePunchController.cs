using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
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

        private readonly IAuthorizationService _authorization;

        public PhonePunchController(IPhonePunchService punches, IAuthorizationService authorization)
        {
            _punches = punches;
            _authorization = authorization;
        }

        /// <summary>Records a punch the phone app kept, with the time of the tap. Safe to send again.</summary>
        [HttpPost]
        [Authorize(Policy = "shift-events.create")]
        [ProducesResponseType(typeof(PhonePunchResponse), 200)]
        [ProducesResponseType(403)]
        [ProducesResponseType(404)]
        public async Task<ActionResult<PhonePunchResponse>> Punch(string companyId, [FromBody] PhonePunchRequest request)
        {
            if (!int.TryParse(User.FindFirstValue("personId"), out var personId))
            {
                return StatusCode(403, new { code = "NOT_AN_EMPLOYEE", message = "Sign in with the Loqzen app to clock in." });
            }
            if (request.PersonId != personId)
            {
                return StatusCode(403, new { code = "other_person", message = "This punch belongs to another person." });
            }

            try
            {
                return Ok(await _punches.PunchAsync(companyId, personId, request));
            }
            catch (PhonePunchRejectedException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, message = ex.Message });
            }
        }
    }
}
