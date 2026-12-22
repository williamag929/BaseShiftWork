using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.DailyReports;

public class DailyReportHoursTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    public void Dispose() => _w.Dispose();

    private DailyReportService Sut() => new(
        _w.Db, new Mock<IWeatherService>().Object, new Mock<IProcoreService>().Object, _w.Service(), NullLogger<DailyReportService>.Instance);

    private async Task<LocationDailyReport> Report(int day = 5)
    {
        await _w.Db.SaveChangesAsync();
        return await Sut().GetOrCreateAsync(CompanyId, SiteA, Day(1, day));
    }

    [Fact]
    public async Task Report_CountsKioskAndPhonePunches()
    {
        _w.Punch(5, "ClockIn", Utc(1, 5, 7), SiteA);
        _w.Punch(5, "ClockOut", Utc(1, 5, 15, 30), SiteA);
        _w.Worked(6, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);

        var report = await Report();

        Assert.Equal(2, report.TotalEmployees);
        Assert.Equal(16.0m, report.TotalHours);
    }

    [Fact]
    public async Task Report_IncludesUnscheduledPersonAtSite()
    {
        _w.Schedule(6, Wall(1, 5, 7), Wall(1, 5, 15), SiteA);
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);

        Assert.Equal(1, (await Report()).TotalEmployees);
    }

    [Fact]
    public async Task Report_ExcludesUnfinishedShifts()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);
        _w.Punch(6, "clockin", Utc(1, 5, 7), SiteA);

        var report = await Report();

        Assert.Equal(1, report.TotalEmployees);
        Assert.Equal(8.0m, report.TotalHours);
    }

    [Fact]
    public async Task Report_EveningShift_CountsOnItsOwnDay()
    {
        _w.Worked(5, Utc(1, 5, 14), Utc(1, 5, 22), SiteA);

        Assert.Equal(7.5m, (await Report(5)).TotalHours);
        Assert.Equal(0m, (await Report(6)).TotalHours);
    }

    [Fact]
    public async Task Report_DraftFollowsNewPunches_UntilSubmitted()
    {
        Assert.Equal(0, (await Report()).TotalEmployees);

        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);
        var draft = await Report();
        Assert.Equal(8.0m, draft.TotalHours);

        draft.Status = "Submitted";
        _w.Worked(6, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);
        Assert.Equal(1, (await Report()).TotalEmployees);
    }
}
