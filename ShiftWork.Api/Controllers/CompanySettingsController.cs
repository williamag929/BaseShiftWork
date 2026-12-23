using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers;

[ApiController]
[Route("api/companies/{companyId}/settings")]
public class CompanySettingsController : ControllerBase
{
    private readonly ICompanySettingsService _settingsService;
    private readonly IMapper _mapper;
    private readonly IKioskAdminPasswordService _passwords;

    public CompanySettingsController(ICompanySettingsService settingsService, IMapper mapper, IKioskAdminPasswordService passwords)
    {
        _settingsService = settingsService;
        _mapper = mapper;
        _passwords = passwords;
    }

    /// <summary>
    /// Get company settings. Creates default settings if none exist.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = "company-settings.read")]
    public async Task<ActionResult<CompanySettingsDto>> GetSettings(string companyId)
    {
        var settings = await _settingsService.GetOrCreateSettings(companyId);
        return Ok(Show(settings));
    }

    /// <summary>
    /// Update company settings
    /// </summary>
    [HttpPut]
    [Authorize(Policy = "company-settings.update")]
    public async Task<ActionResult<CompanySettingsDto>> UpdateSettings(
        string companyId, 
        [FromBody] CompanySettingsDto settingsDto)
    {
        if (settingsDto.CompanyId != companyId)
        {
            return BadRequest("CompanyId in URL does not match CompanyId in request body.");
        }

        var existingSettings = await _settingsService.GetSettingsByCompanyId(companyId);
        
        if (existingSettings == null)
        {
            return NotFound($"Settings for company {companyId} not found.");
        }

        // Hash the kiosk admin password if provided
        if (!string.IsNullOrWhiteSpace(settingsDto.KioskAdminPassword))
        {
            if (!_passwords.IsAcceptable(settingsDto.KioskAdminPassword))
                return BadRequest(new { code = "kiosk_admin_password_weak", message = "Choose a password of at least 6 characters that is not a common one." });
            existingSettings.KioskAdminPasswordHash = _passwords.Hash(settingsDto.KioskAdminPassword);
        }

        // Map DTO to entity, preserving SettingsId and password hash
        var updatedSettings = _mapper.Map<CompanySettingsDto, Models.CompanySettings>(settingsDto, existingSettings);
        
        var result = await _settingsService.UpdateSettings(updatedSettings);
        
        return Ok(Show(result));
    }

    // The password is never returned, only whether there is one.
    private CompanySettingsDto Show(Models.CompanySettings settings)
    {
        var dto = _mapper.Map<CompanySettingsDto>(settings);
        dto.KioskAdminPassword = null;
        dto.KioskAdminPasswordSet = _passwords.IsSet(settings.KioskAdminPasswordHash);
        return dto;
    }
}
