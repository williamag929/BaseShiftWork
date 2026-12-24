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

    private readonly IBreakRuleService _breakRules;

    public CompanySettingsController(ICompanySettingsService settingsService, IMapper mapper, IKioskAdminPasswordService passwords, IBreakRuleService breakRules)
    {
        _breakRules = breakRules;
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
        return Ok(await Show(settings));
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

        // Before reading: a second save waits, and then sees what the first one wrote.
        await using var transaction = await _breakRules.LockAsync(companyId);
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

        // Before the mapping: the change is judged against what is stored.
        var tooEarly = await _breakRules.ChangeAsync(existingSettings, new BreakRuleChange(settingsDto.AutoDeductBreakMinutes,
            settingsDto.AutoDeductBreakOnceADay, settingsDto.AutoDeductBreakMinHours, settingsDto.AutoDeductBreakFrom));
        if (tooEarly != null)
            return BadRequest(new { code = "break_rule_too_early", earliest = tooEarly, message = "Days already worked or approved keep their rule." });

        // Map DTO to entity, preserving SettingsId and password hash
        var updatedSettings = _mapper.Map<CompanySettingsDto, Models.CompanySettings>(settingsDto, existingSettings);
        
        var result = await _settingsService.UpdateSettings(updatedSettings);
        if (transaction != null) await transaction.CommitAsync();
        
        return Ok(await Show(result));
    }

    // The password is never returned, only whether there is one.
    private async Task<CompanySettingsDto> Show(Models.CompanySettings settings)
    {
        var dto = _mapper.Map<CompanySettingsDto>(settings);
        dto.KioskAdminPassword = null;
        dto.KioskAdminPasswordSet = _passwords.IsSet(settings.KioskAdminPasswordHash);
        var rule = await _breakRules.GetAsync(settings);
        if (rule != null)
        {
            (dto.AutoDeductBreakMinutes, dto.AutoDeductBreakOnceADay, dto.AutoDeductBreakMinHours) = (rule.Minutes, rule.OnceADay, rule.MinHours);
            dto.BreakRule = new BreakRuleDatesDto(rule.From, rule.Earliest, rule.Suggested,
                new BreakRuleDto(rule.Today.Minutes, rule.Today.OnceADay, rule.Today.MinHours));
        }
        return dto;
    }
}
