using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

public sealed class KioskNewCompanyTests : IDisposable
{
    private readonly ShiftWorkContext _db = new(new DbContextOptionsBuilder<ShiftWorkContext>()
        .UseTestDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task ACompanyThatSignsUp_RequiresTabletActivation()
    {
        var registration = new CompanyRegistrationService(_db, new Mock<ISandboxService>().Object, new RoleSeedService(_db));

        var (company, _) = await registration.CreateAsync(
            new NewCompany("Acme", "hello@acme.test", null, "America/New_York"),
            new NewOwner("uid-1", "owner@acme.test", "Olga", EmailVerified: true));

        var settings = await _db.CompanySettings.SingleAsync(s => s.CompanyId == company.CompanyId);
        Assert.True(settings.KioskRequireDeviceKey);
        Assert.Equal("America/New_York", settings.DefaultTimeZone);
        await StartsWithTheNewBreakRule(company.CompanyId);
    }

    [Fact]
    public async Task ACompanyCreatedThroughTheApi_RequiresTabletActivation()
    {
        var company = new Company { CompanyId = "new-1", Name = "Acme", Email = "hello@acme.test", Address = "", PhoneNumber = "", TimeZone = "" };

        await new CompanyService(_db, NullLogger<CompanyService>.Instance).CreateCompanyAsync(company);

        var settings = await _db.CompanySettings.SingleAsync(s => s.CompanyId == company.CompanyId);
        Assert.True(settings.KioskRequireDeviceKey);
        Assert.Equal("UTC", settings.DefaultTimeZone);
        await StartsWithTheNewBreakRule(company.CompanyId);
    }

    // Read from a second look at the database: the rule must have been saved, not only added.
    private async Task StartsWithTheNewBreakRule(string companyId)
    {
        var rule = await _db.BreakRuleVersions.AsNoTracking().SingleAsync(v => v.CompanyId == companyId);
        Assert.Equal((DateOnly.MinValue, 30, true, 6m), (rule.EffectiveFrom, rule.Minutes, rule.OnceADay, rule.MinHours));
    }

    [Fact]
    public async Task ACompanyThatAlreadyExisted_IsLeftAsItWas()
    {
        _db.Companies.Add(new Company { CompanyId = "old", Name = "Old", Email = "o@x.test", Address = "", PhoneNumber = "", TimeZone = "America/New_York" });
        await _db.SaveChangesAsync();

        Assert.False((await new CompanySettingsService(_db).GetOrCreateSettings("old")).KioskRequireDeviceKey);
    }
}
