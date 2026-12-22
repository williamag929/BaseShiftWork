using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

public class WorkedTimeServiceTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    public void Dispose() => _w.Dispose();

    private async Task<IReadOnlyList<AttributedShift>> Get(int day, int? toDay = null, int? person = null, int? site = null)
    {
        await _w.Db.SaveChangesAsync();
        return await _w.Service().GetAsync(CompanyId, Day(1, day), Day(1, toDay ?? day), person, site);
    }

    [Fact]
    public async Task UsesPunchLocationBeforeSchedule()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteB);
        _w.Schedule(5, Wall(1, 5, 7), Wall(1, 5, 15), SiteA, AreaA);

        var shift = Assert.Single(await Get(5));

        Assert.Equal(SiteB, shift.LocationId);
        Assert.Null(shift.AreaId);
    }

    [Fact]
    public async Task UsesTheSiteInsideEventObject_WhenThePunchHasNoLocation()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), eventObject: "{\"LocationId\":2,\"Name\":\"145 Broome St\"}");
        _w.Punch(5, "clockout", Utc(1, 5, 15));

        Assert.Equal(SiteB, Assert.Single(await Get(5)).LocationId);
    }

    [Fact]
    public async Task FindsSiteFromSchedule_WhenPunchHasNone()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15));
        _w.Schedule(5, Wall(1, 5, 7), Wall(1, 5, 15), SiteA, AreaA);

        var shift = Assert.Single(await Get(5));

        Assert.Equal(SiteA, shift.LocationId);
        Assert.Equal(AreaA, shift.AreaId);
    }

    [Fact]
    public async Task PicksTheScheduleNearestTheClockIn()
    {
        _w.Worked(5, Utc(1, 5, 16), Utc(1, 5, 20));
        _w.Schedule(5, Wall(1, 5, 7), Wall(1, 5, 11), SiteA);
        _w.Schedule(5, Wall(1, 5, 16), Wall(1, 5, 20), SiteB);

        Assert.Equal(SiteB, Assert.Single(await Get(5)).LocationId);
    }

    [Fact]
    public async Task FindsSiteFromScheduleShift_WhenNoSchedule()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15));
        _w.ScheduleShift(5, Wall(1, 5, 7), Wall(1, 5, 15), SiteB, AreaB);

        var shift = Assert.Single(await Get(5));

        Assert.Equal(SiteB, shift.LocationId);
        Assert.Equal(AreaB, shift.AreaId);
    }

    [Fact]
    public async Task IgnoresVoidSchedules()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15));
        _w.Schedule(5, Wall(1, 5, 7), Wall(1, 5, 15), SiteA, status: "void");

        Assert.Null(Assert.Single(await Get(5)).LocationId);
    }

    [Fact]
    public async Task EveningShiftOnLastDay_IsIncluded()
    {
        _w.Worked(5, Utc(1, 5, 14), Utc(1, 5, 22), SiteA);

        Assert.Equal(450, Assert.Single(await Get(5)).Shift.WorkedMinutes);
    }

    [Fact]
    public async Task PreviousDayOvernight_IsExcluded()
    {
        _w.Worked(5, Utc(1, 4, 22), Utc(1, 5, 6), SiteA);

        Assert.Empty(await Get(5));
        Assert.Single(await Get(4));
    }

    [Fact]
    public async Task FiltersByLocationAfterAttribution()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15));
        _w.Schedule(5, Wall(1, 5, 7), Wall(1, 5, 15), SiteA);
        _w.Worked(6, Utc(1, 5, 7), Utc(1, 5, 15), SiteB);

        Assert.Equal(5, Assert.Single(await Get(5, site: SiteA)).Shift.PersonId);
    }

    [Fact]
    public async Task NeverReturnsAnotherCompany()
    {
        _w.Site(50, "Other site", companyId: "88");
        _w.Punch(5, "clockin", Utc(1, 5, 7), 50, companyId: "88");
        _w.Punch(5, "clockout", Utc(1, 5, 15), 50, companyId: "88");
        _w.Worked(6, Utc(1, 5, 7), Utc(1, 5, 15), 50);

        var shift = Assert.Single(await Get(5));

        Assert.Equal(6, shift.Shift.PersonId);
        Assert.Null(shift.LocationId);
    }

    [Fact]
    public async Task UsesCompanyBreakSetting()
    {
        _w.Db.CompanySettings.Single().AutoDeductBreakMinutes = 0;
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);

        var shift = Assert.Single(await Get(5)).Shift;

        Assert.Equal(510, shift.WorkedMinutes);
        Assert.False(shift.BreakAutoDeducted);
    }

    [Fact]
    public async Task ReadsFlagsFromEventObject()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA, "{\"manualClockIn\":true}");
        _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA, "{\"autoClockOut\":true}");

        var shift = Assert.Single(await Get(5)).Shift;

        Assert.True(shift.Manual);
        Assert.True(shift.AutoClockOut);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[1,2]")]
    [InlineData("\"text\"")]
    public async Task MalformedEventObject_DoesNotFail(string eventObject)
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA, eventObject);
        _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA, eventObject);

        Assert.False(Assert.Single(await Get(5)).Shift.AutoClockOut);
    }

    [Fact]
    public async Task SiteInAnotherZone_UsesItsOwnDay()
    {
        _w.Site(60, "Los Angeles", timeZone: "America/Los_Angeles");
        // 11:30 PM on January 4 in Los Angeles is 2:30 AM on January 5 in New York.
        _w.Worked(5, Utc(1, 5, 2, 30), Utc(1, 5, 8, 30), 60);

        Assert.Equal(Day(1, 4), Assert.Single(await Get(4)).Shift.Day);
        Assert.Empty(await Get(5));
    }
}
