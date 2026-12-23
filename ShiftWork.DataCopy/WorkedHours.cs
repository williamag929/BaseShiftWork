using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;

namespace ShiftWork.DataCopy;

/// <summary>The shifts of every company, counted by the same code that fills the timesheets.</summary>
internal static class WorkedHours
{
    public static async Task<Dictionary<(string Company, int Person, DateOnly Day), List<AttributedShift>>> ReadAsync(ShiftWorkContext db, DateTimeOffset now)
    {
        var all = new Dictionary<(string, int, DateOnly), List<AttributedShift>>();
        if (!await db.ShiftEvents.AnyAsync()) return all;

        var first = DateOnly.FromDateTime(await db.ShiftEvents.MinAsync(e => e.EventDate)).AddDays(-1);
        var last = DateOnly.FromDateTime(await db.ShiftEvents.MaxAsync(e => e.EventDate)).AddDays(1);
        var hours = new WorkedTimeService(db, new SettingsWithoutWriting(db), new CompanyTimeZoneService(db), new StoppedClock(now));
        foreach (var company in await db.ShiftEvents.Select(e => e.CompanyId).Distinct().ToListAsync())
            foreach (var day in (await hours.GetAsync(company, first, last)).GroupBy(s => (Key(company), s.Shift.PersonId, s.Shift.Day)))
                all[day.Key] = day.ToList();
        return all;
    }

    /// <summary>Both databases compare text without looking at upper or lower case.</summary>
    public static string Key(string companyId) => companyId.TrimEnd().ToLowerInvariant();

    private sealed class StoppedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>The service of the API creates the settings that are missing. Here the old database is only read.</summary>
    private sealed class SettingsWithoutWriting(ShiftWorkContext db) : ICompanySettingsService
    {
        public Task<CompanySettings?> GetSettingsByCompanyId(string companyId) => db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(s => s.CompanyId == companyId);
        public async Task<CompanySettings> GetOrCreateSettings(string companyId) => await GetSettingsByCompanyId(companyId) ?? new CompanySettings { CompanyId = companyId };
        public Task<CompanySettings> CreateDefaultSettings(string companyId) => throw new NotSupportedException();
        public Task<CompanySettings> UpdateSettings(CompanySettings settings) => throw new NotSupportedException();
    }
}
