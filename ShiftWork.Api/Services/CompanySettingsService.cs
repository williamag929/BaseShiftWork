using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services;

public class CompanySettingsService : ICompanySettingsService
{
    private readonly ShiftWorkContext _context;

    public CompanySettingsService(ShiftWorkContext context)
    {
        _context = context;
    }

    // Tablet activation is switched on here and not as a database default, which would also switch it on for
    // companies whose tablets are already running without it.
    public static CompanySettings ForNewCompany(string companyId, string? timeZone) => new()
    {
        CompanyId = companyId,
        DefaultTimeZone = string.IsNullOrWhiteSpace(timeZone) ? "UTC" : timeZone,
        KioskRequireDeviceKey = true,
        LastUpdatedAt = DateTime.UtcNow,
        LastUpdatedBy = "System",
    };

    public async Task<CompanySettings?> GetSettingsByCompanyId(string companyId)
    {
        return await _context.CompanySettings
            .FirstOrDefaultAsync(s => s.CompanyId == companyId);
    }

    public async Task<CompanySettings> CreateDefaultSettings(string companyId)
    {
        var companyZone = await _context.Companies.Where(c => c.CompanyId == companyId).Select(c => c.TimeZone).FirstOrDefaultAsync();
        var settings = new CompanySettings
        {
            CompanyId = companyId,
            DefaultTimeZone = string.IsNullOrWhiteSpace(companyZone) ? "UTC" : companyZone,
            // All default values are set in the model
            LastUpdatedAt = DateTime.UtcNow,
            LastUpdatedBy = "System"
        };

        _context.CompanySettings.Add(settings);
        await _context.SaveChangesAsync();

        return settings;
    }

    public async Task<CompanySettings> UpdateSettings(CompanySettings settings)
    {
        settings.LastUpdatedAt = DateTime.UtcNow;
        settings.LastUpdatedBy = settings.LastUpdatedBy ?? "System";
        _context.CompanySettings.Update(settings);
        // The settings page does not know this switch, so its save must not turn it off.
        _context.Entry(settings).Property(s => s.KioskRequireDeviceKey).IsModified = false;

        // Keep Company.TimeZone in sync so ShiftEventService always has the current value.
        if (!string.IsNullOrWhiteSpace(settings.DefaultTimeZone))
        {
            var company = await _context.Companies.FindAsync(settings.CompanyId);
            // Older settings rows hold the untouched "UTC" default. The settings page doesn't offer UTC,
            // so here it means "never chosen" and must not replace the zone picked at registration.
            if (company != null && settings.DefaultTimeZone == "UTC" && !string.IsNullOrWhiteSpace(company.TimeZone))
                settings.DefaultTimeZone = company.TimeZone;
            else if (company != null)
                company.TimeZone = settings.DefaultTimeZone;
        }

        await _context.SaveChangesAsync();

        return settings;
    }

    public async Task<CompanySettings> GetOrCreateSettings(string companyId)
    {
        var settings = await GetSettingsByCompanyId(companyId);
        
        if (settings == null)
        {
            settings = await CreateDefaultSettings(companyId);
        }

        return settings;
    }
}
