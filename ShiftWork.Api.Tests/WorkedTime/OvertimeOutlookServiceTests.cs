using ShiftWork.Api.Models;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

// The week of Sunday 3 to Saturday 9 January 2027. Every shift loses a 30-minute break.
public class OvertimeOutlookServiceTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();

    public OvertimeOutlookServiceTests() => _w.Person(5, "Luis");
    public void Dispose() => _w.Dispose();

    private async Task<ShiftWork.Api.DTOs.OvertimeOutlookDto> At(int day, int hour)
    {
        await _w.Db.SaveChangesAsync();
        _w.Clock.AdjustTime(new DateTimeOffset(Utc(1, day, hour)));
        return await _w.Outlook().GetAsync(CompanyId);
    }

    [Fact]
    public async Task CountsWhatIsWorkedAndWhatIsStillPlanned()
    {
        for (var day = 4; day <= 7; day++) _w.Worked(5, Utc(1, day, 7), Utc(1, day, 16), SiteA); // 4 x 8.5 = 34
        _w.Schedule(5, Wall(1, 8, 7), Wall(1, 8, 16), SiteA); // 8.5 more

        var luis = Assert.Single((await At(7, 20)).People);

        Assert.Equal((34d, 8.5d, 0d, 2.5d), (luis.WorkedHours, luis.PlannedHours, luis.OvertimeHours, luis.ExpectedOvertimeHours));
    }

    [Fact]
    public async Task ManyPunchesOnAShortDay_AreNotOvertime()
    {
        for (var hour = 7; hour < 13; hour += 2) _w.Worked(5, Utc(1, 4, hour), Utc(1, 4, hour + 1), SiteA);
        Assert.Empty((await At(4, 20)).People);
    }

    [Fact]
    public async Task TheShiftInProgress_CountsUntilItsPlannedEnd()
    {
        for (var day = 4; day <= 7; day++) _w.Worked(5, Utc(1, day, 7), Utc(1, day, 17), SiteA); // 4 x 9.5 = 38
        _w.Schedule(5, Wall(1, 8, 7), Wall(1, 8, 16), SiteA);
        _w.Punch(5, "clockin", Utc(1, 8, 7), SiteA);

        var luis = Assert.Single((await At(8, 8)).People);

        Assert.Equal((38.5d, 8d, 0d, 6.5d), (luis.WorkedHours, luis.PlannedHours, luis.OvertimeHours, luis.ExpectedOvertimeHours));
    }

    [Fact]
    public async Task ShiftsOnApprovedDaysOff_AreNotExpected()
    {
        for (var day = 4; day <= 7; day++) _w.Worked(5, Utc(1, day, 7), Utc(1, day, 16), SiteA);
        _w.Schedule(5, Wall(1, 8, 7), Wall(1, 8, 16), SiteA);
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { CompanyId = CompanyId, PersonId = 5, Status = "Approved", StartDate = new DateTime(2027, 1, 8), EndDate = new DateTime(2027, 1, 8) });
        Assert.Empty((await At(7, 20)).People);
    }

    [Fact]
    public async Task AShiftThatStartedWithoutThem_StillCountsWhatIsLeft()
    {
        for (var day = 4; day <= 7; day++) _w.Worked(5, Utc(1, day, 7), Utc(1, day, 17), SiteA); // 38
        _w.Schedule(5, Wall(1, 8, 7), Wall(1, 8, 16), SiteA);
        Assert.Equal(7.5, Assert.Single((await At(8, 8)).People).PlannedHours);
    }

    [Fact]
    public async Task HoursOffOnSeveralDays_AreTakenFromEachDay()
    {
        for (var day = 4; day <= 8; day++) _w.Schedule(5, Wall(1, day, 7), Wall(1, day, 17), SiteA); // 5 x 9.5 = 47.5
        _w.Db.TimeOffRequests.Add(new TimeOffRequest
        {
            CompanyId = CompanyId, PersonId = 5, Status = "Approved", StartDate = new DateTime(2027, 1, 4), EndDate = new DateTime(2027, 1, 5),
            IsPartialDay = true, PartialStartTime = new TimeSpan(15, 0, 0), PartialEndTime = new TimeSpan(17, 0, 0),
        });
        Assert.Equal(43.5, Assert.Single((await At(3, 12)).People).PlannedHours);
    }

    [Fact]
    public async Task TheLimitIsTheCompanys()
    {
        for (var day = 4; day <= 8; day++) _w.Worked(5, Utc(1, day, 7), Utc(1, day, 16), SiteA); // 42.5
        Assert.Equal(2.5, Assert.Single((await At(8, 20)).People).OvertimeHours);

        _w.Db.CompanySettings.Local.Single().WeeklyOvertimeThreshold = 48;
        var at48 = await At(8, 20);
        Assert.Empty(at48.People);
        Assert.Equal((48m, Day(1, 3), Day(1, 9)), (at48.WeeklyLimitHours, at48.WeekStart, at48.WeekEnd));
    }
}
