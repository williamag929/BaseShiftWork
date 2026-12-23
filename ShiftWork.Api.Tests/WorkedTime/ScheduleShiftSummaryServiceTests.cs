using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

public class ScheduleShiftSummaryServiceTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    public ScheduleShiftSummaryServiceTests() => _w.Person(5, "Ana");
    public void Dispose() => _w.Dispose();

    private async Task<List<ScheduleShiftSummaryDto>> Get(int day = 5, int? site = null)
    {
        await _w.Db.SaveChangesAsync();
        return await _w.Summaries()
            .GetScheduleShiftSummary(CompanyId, new DateTime(2027, 1, day), new DateTime(2027, 1, day), site, null);
    }

    // Monday 4 to Friday 8 January 2027: ten hours a day less the half-hour break is 47.5.
    private void FiveLongDays(int site = SiteA)
    {
        for (var day = 4; day <= 8; day++) _w.Worked(5, Utc(1, day, 7), Utc(1, day, 17), day == 8 ? site : SiteA);
    }

    [Fact]
    public async Task Overtime_CountsTheWholeWeek_WhenOneDayIsAskedFor()
    {
        FiveLongDays();

        Assert.Equal(0, Assert.Single(await Get(7)).OvertimeHours);
        var friday = Assert.Single(await Get(8));
        Assert.Equal(7.5, friday.OvertimeHours);
        Assert.Equal(2, friday.RegularHours);
        Assert.Equal(9.5, friday.TotalHours);
    }

    [Fact]
    public async Task Overtime_CountsEverySite_WhenOneSiteIsAskedFor()
    {
        FiveLongDays(SiteB);
        Assert.Equal(7.5, Assert.Single(await Get(8, SiteB)).OvertimeHours);
    }

    [Fact]
    public async Task Overtime_FollowsTheCompanyLimits()
    {
        FiveLongDays();
        var settings = _w.Db.CompanySettings.Single();
        settings.DailyOvertimeThreshold = 8;
        settings.WeeklyOvertimeThreshold = 0;

        Assert.Equal(1.5, Assert.Single(await Get(4)).OvertimeHours);
    }

    [Fact]
    public async Task ADayMarkedAvoid_DoesNotUseUpTheWeek()
    {
        FiveLongDays();
        _w.Db.ShiftSummaryApprovals.Add(new ShiftSummaryApproval { CompanyId = CompanyId, PersonId = 5, Day = new DateTime(2027, 1, 4), Status = "avoid" });

        Assert.Equal(0, Assert.Single(await Get(4)).OvertimeHours);
        Assert.Equal(0, Assert.Single(await Get(8)).OvertimeHours);
    }

    [Fact]
    public async Task PayPeriods_UseTheCompanyDay()
    {
        var settings = _w.Db.CompanySettings.Single();
        settings.PayrollPeriod = "Monthly";
        await _w.Db.SaveChangesAsync();
        _w.Clock.SetUtcNow(new DateTimeOffset(2027, 3, 1, 3, 0, 0, TimeSpan.Zero)); // still 28 February in New York

        var periods = await _w.Summaries().GetPayPeriodsAsync(CompanyId);

        Assert.Equal(new PayPeriod(Day(2, 1), Day(2, 28)), periods.Current);
        Assert.Equal(new PayPeriod(Day(1, 1), Day(1, 31)), periods.Previous);
    }

    [Fact]
    public async Task KioskPunches_Appear()
    {
        _w.Punch(5, "ClockIn", Utc(1, 5, 7), SiteA);
        _w.Punch(5, "ClockOut", Utc(1, 5, 15, 30), SiteA);

        var row = Assert.Single(await Get());

        Assert.Equal("Ana", row.PersonName);
        Assert.Equal("1633 Broadway", row.LocationName);
        Assert.Equal(8, row.TotalHours);
        Assert.Equal(30, row.BreakTime);
        Assert.True(row.BreakAutoDeducted);
        Assert.Null(row.Issue);
        Assert.Equal(new DateTime(2027, 1, 5), row.Day);
    }

    [Fact]
    public async Task EveningShift_Appears()
    {
        _w.Worked(5, Utc(1, 5, 14), Utc(1, 5, 22), SiteA);
        Assert.Equal(7.5, Assert.Single(await Get()).TotalHours);
    }

    [Fact]
    public async Task SplitShift_IsOneRow()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 11), SiteA);
        _w.Worked(5, Utc(1, 5, 13), Utc(1, 5, 17), SiteA);

        var row = Assert.Single(await Get());

        Assert.Equal(7, row.TotalHours);
        Assert.Equal(60, row.BreakTime);
        Assert.Equal(2, row.ShiftCount);
        Assert.Equal(Utc(1, 5, 7), row.MinStartTime);
        Assert.Equal(Utc(1, 5, 17), row.MaxEndTime);
    }

    [Fact]
    public async Task MissingClockOut_IsShownWithIssue()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);

        var row = Assert.Single(await Get());

        Assert.Equal("missing-clock-out", row.Issue);
        Assert.Equal(0, row.TotalHours);
        Assert.Null(row.MaxEndTime);
    }

    [Fact]
    public async Task StillWorking_HasIssueOpen()
    {
        _w.Clock.SetUtcNow(new DateTimeOffset(2027, 2, 2, 15, 0, 0, TimeSpan.Zero));
        _w.Punch(5, "clockin", Utc(2, 2, 7), SiteA);
        await _w.Db.SaveChangesAsync();

        var rows = await _w.Summaries()
            .GetScheduleShiftSummary(CompanyId, new DateTime(2027, 2, 2), new DateTime(2027, 2, 2), null, null);

        Assert.Equal("open", Assert.Single(rows).Issue);
    }

    [Fact]
    public async Task AutoClockOut_KeepsItsHoursAndHasAnIssue()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        _w.Punch(5, "clockout", Utc(1, 5, 19), SiteA, "{\"autoClockOut\":true}");

        var row = Assert.Single(await Get());

        Assert.Equal("auto-clock-out", row.Issue);
        Assert.Equal(11.5, row.TotalHours);
    }

    [Fact]
    public async Task LocationFilter_UsesAttributedSite()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15));
        _w.Schedule(5, Wall(1, 5, 7), Wall(1, 5, 15), SiteB, AreaB);

        Assert.Empty(await Get(site: SiteA));
        var row = Assert.Single(await Get(site: SiteB));
        Assert.Equal("Roof B", row.AreaName);
    }

    [Fact]
    public async Task ApprovalStatus_IsJoinedByPersonAndDay()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        _w.Worked(5, Utc(1, 6, 7), Utc(1, 6, 15), SiteA);
        _w.Db.ShiftSummaryApprovals.Add(new ShiftSummaryApproval { CompanyId = CompanyId, PersonId = 5, Day = new DateTime(2027, 1, 5), Status = "approved", ApprovedBy = 9 });

        var approved = Assert.Single(await Get(5));
        Assert.Equal("approved", approved.Status);
        Assert.Equal(9, approved.ApprovedBy);
        Assert.Equal("shifted", Assert.Single(await Get(6)).Status);
    }
}
