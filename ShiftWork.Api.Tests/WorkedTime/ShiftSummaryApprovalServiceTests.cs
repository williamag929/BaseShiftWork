using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

public class ShiftSummaryApprovalServiceTests : IDisposable
{
    private static readonly ActingPerson Manager = new(9, "cu-9");
    private readonly WorkedTimeWorld _w = new();

    public ShiftSummaryApprovalServiceTests()
    {
        _w.Person(5, "Ana");
        _w.Person(50, "Other", companyId: "88");
    }

    public void Dispose() => _w.Dispose();

    private async Task<ApprovalResult> Set(string status, int person = 5)
    {
        await _w.Db.SaveChangesAsync();
        return await new ShiftSummaryApprovalService(_w.Db, _w.Service(), _w.Clock).SetAsync(CompanyId,
            new UpdateShiftSummaryApprovalRequest { PersonId = person, Day = new DateTime(2027, 1, 5), Status = status }, Manager);
    }

    private async Task<List<ScheduleShiftSummaryDto>> Summary(int? site = null) =>
        await new ScheduleShiftSummaryService(_w.Db, _w.Service())
            .GetScheduleShiftSummary(int.Parse(CompanyId), new DateTime(2027, 1, 5), new DateTime(2027, 1, 5), site, null);

    [Fact]
    public async Task Approve_StoresMinutes()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 11), SiteA);
        _w.Worked(5, Utc(1, 5, 12), Utc(1, 5, 16), SiteB);

        Assert.True((await Set("approved")).Ok);

        var row = Assert.Single(_w.Db.ShiftSummaryApprovals);
        Assert.Equal(420, row.ApprovedMinutes);
        Assert.Equal(9, row.ApprovedBy);
        Assert.Equal("cu-9", row.ApprovedByCompanyUserId);
        Assert.NotNull(row.ApprovedAt);
        Assert.All(await Summary(), r => Assert.Equal("approved", r.Status));
        Assert.False(Assert.Single(await Summary(SiteA)).ChangedAfterApproval);
    }

    [Fact]
    public async Task SameMinutesAtAnotherHourOrSite_NeedsApprovalAgain()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);
        await Set("approved");
        foreach (var punch in _w.Db.ShiftEvents) punch.EventDate = punch.EventDate.AddHours(1);
        await _w.Db.SaveChangesAsync();
        Assert.True(Assert.Single(await Summary()).ChangedAfterApproval);

        await Set("approved");
        Assert.False(Assert.Single(await Summary()).ChangedAfterApproval);
        foreach (var punch in _w.Db.ShiftEvents) punch.LocationId = SiteB;
        await _w.Db.SaveChangesAsync();
        Assert.Equal("shifted", Assert.Single(await Summary()).Status);
    }

    [Fact]
    public async Task ApprovedBeforeHoursWereKept_SaysSo()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 11), SiteA);
        _w.Db.ShiftSummaryApprovals.Add(new ShiftSummaryApproval { CompanyId = CompanyId, PersonId = 5, Day = new DateTime(2027, 1, 5), Status = "approved" });
        await _w.Db.SaveChangesAsync();

        var row = Assert.Single(await Summary());
        Assert.Equal(("approved", true), (row.Status, row.ApprovedWithoutHours));

        await Set("approved");
        Assert.False(Assert.Single(await Summary()).ApprovedWithoutHours);
    }

    [Fact]
    public async Task Approve_OpenOrUnfinishedDay_IsRefused()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 11), SiteA);
        _w.Punch(5, "clockin", Utc(1, 5, 12), SiteB);

        var result = await Set("approved");

        Assert.Equal(409, result.StatusCode);
        Assert.Equal("Finish the clock-in and clock-out first.", result.Error);
        Assert.Empty(_w.Db.ShiftSummaryApprovals);
    }

    [Fact]
    public async Task PunchEditedAfterApproval_ShowsShiftedAndChanged()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        var clockOut = _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA);
        await Set("approved");

        clockOut.EventDate = Utc(1, 5, 17);
        await _w.Db.SaveChangesAsync();

        var row = Assert.Single(await Summary());
        Assert.Equal("shifted", row.Status);
        Assert.True(row.ChangedAfterApproval);
        Assert.Equal("approved", Assert.Single(_w.Db.ShiftSummaryApprovals).Status);
        Assert.Equal(450, _w.Db.ShiftSummaryApprovals.Single().ApprovedMinutes);
    }

    [Fact]
    public async Task ClockInAddedAfterApproval_ShowsChanged_EvenWithTheSameMinutes()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        await Set("approved");

        _w.Punch(5, "clockin", Utc(1, 5, 18), SiteB);
        await _w.Db.SaveChangesAsync();

        Assert.All(await Summary(), r => Assert.True(r.ChangedAfterApproval));
    }

    [Fact]
    public async Task ApprovalFromBeforeThisChange_StaysApproved()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        _w.Db.ShiftSummaryApprovals.Add(new ShiftSummaryApproval { CompanyId = CompanyId, PersonId = 5, Day = new DateTime(2027, 1, 5), Status = "approved" });
        await _w.Db.SaveChangesAsync();

        var row = Assert.Single(await Summary());
        Assert.Equal("approved", row.Status);
        Assert.False(row.ChangedAfterApproval);
    }

    [Fact]
    public async Task UnknownStatus_IsRefused() => Assert.Equal(400, (await Set("paid")).StatusCode);

    [Fact]
    public async Task PersonFromAnotherCompany_IsRefused() => Assert.Equal(404, (await Set("approved", person: 50)).StatusCode);

    [Fact]
    public async Task OtherStatus_ClearsTheApprovedMinutes()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        await Set("approved");
        Assert.True((await Set("avoid")).Ok);

        var row = Assert.Single(_w.Db.ShiftSummaryApprovals);
        Assert.Null(row.ApprovedMinutes);
        Assert.Null(row.ApprovedAt);
    }
}
