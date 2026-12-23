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

        public PhonePunchController(IPhonePunchService punches) => _punches = punches;

        /// <summary>Records a punch the phone app kept, with the time of the tap. Safe to send again.</summary>
        [HttpPost]
        [Authorize(Policy = "shift-events.create")]
        [ProducesResponseType(typeof(PhonePunchResponse), 200)]
        [ProducesResponseType(403)]
        [ProducesResponseType(404)]
        public Task<ActionResult<PhonePunchResponse>> Punch(string companyId, [FromBody] PhonePunchRequest request) =>
            throw new System.NotImplementedException();
    }
}
