using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    /// <summary>The company's tablets: make a one-time code, list them and switch them off.</summary>
    [ApiController]
    [Authorize]
    [Route("api/companies/{companyId}/kiosk-devices")]
    public class KioskDevicesController : ControllerBase
    {
        private readonly IKioskDeviceService _devices;

        public KioskDevicesController(IKioskDeviceService devices) => _devices = devices;

        [HttpGet]
        [Authorize(Policy = "kiosk.devices.manage")]
        public async Task<ActionResult<IEnumerable<KioskDeviceDto>>> GetAll(string companyId) =>
            Ok(await _devices.ListAsync(companyId));

        [HttpPost]
        [Authorize(Policy = "kiosk.devices.manage")]
        public async Task<ActionResult<KioskDeviceCodeDto>> Create(string companyId, [FromBody] CreateKioskDeviceDto dto) =>
            Ok(await _devices.CreateAsync(companyId, dto.Name));

        [HttpPost("{kioskDeviceId:int}/switch-off")]
        [Authorize(Policy = "kiosk.devices.manage")]
        public async Task<IActionResult> SwitchOff(string companyId, int kioskDeviceId) =>
            await _devices.RevokeAsync(companyId, kioskDeviceId) ? NoContent() : NotFound();

        [HttpGet("require-key")]
        [Authorize(Policy = "kiosk.devices.manage")]
        public async Task<ActionResult<KioskKeySettingDto>> GetRequireKey(string companyId) =>
            Ok(new KioskKeySettingDto { Required = await _devices.GetRequireKeyAsync(companyId) });

        [HttpPut("require-key")]
        [Authorize(Policy = "kiosk.devices.manage")]
        public async Task<IActionResult> SetRequireKey(string companyId, [FromBody] KioskKeySettingDto dto)
        {
            await _devices.SetRequireKeyAsync(companyId, dto.Required);
            return NoContent();
        }
    }
}
