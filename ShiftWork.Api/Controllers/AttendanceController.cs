using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}/attendance")]
    public class AttendanceController : ControllerBase
    {
        private readonly IAttendanceService _attendance;
        public AttendanceController(IAttendanceService attendance) => _attendance = attendance;

        /// <summary>People who should have clocked in or out by now and have not.</summary>
        [HttpGet("now")]
        [Authorize(Policy = "active-sites.view")]
        public async Task<ActionResult<AttendanceNowDto>> GetNow(string companyId) => Ok(await _attendance.GetNowAsync(companyId));
    }
}
