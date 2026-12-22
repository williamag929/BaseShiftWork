using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.WorkedTime;

public class CompanyZoneSettingsTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    private CompanySettingsService Sut => new(_w.Db);
    public void Dispose() => _w.Dispose();

    private string Zone => _w.Db.Companies.Single(c => c.CompanyId == WorkedTimeWorld.CompanyId).TimeZone;

    [Fact]
    public async Task SavingAnUntouchedDefault_KeepsTheCompanyZone()
    {
        var settings = _w.Db.CompanySettings.Single();
        settings.DefaultTimeZone = "UTC";
        settings.AutoDeductBreakMinutes = 0;

        var saved = await Sut.UpdateSettings(settings);

        Assert.Equal(("America/New_York", "America/New_York"), (Zone, saved.DefaultTimeZone));
    }

    [Fact]
    public async Task ChoosingAZone_ChangesTheCompany()
    {
        var settings = _w.Db.CompanySettings.Single();
        settings.DefaultTimeZone = "America/Los_Angeles";
        await Sut.UpdateSettings(settings);
        Assert.Equal("America/Los_Angeles", Zone);
    }

    [Fact]
    public async Task NewSettings_StartWithTheCompanyZone()
    {
        _w.Db.Companies.Add(new Company { CompanyId = "88", Name = "B", Address = "", PhoneNumber = "", Email = "b@x.com", TimeZone = "America/Chicago" });
        await _w.Db.SaveChangesAsync();
        Assert.Equal("America/Chicago", (await Sut.GetOrCreateSettings("88")).DefaultTimeZone);
    }
}
