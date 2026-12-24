using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Payroll;

/// <summary>The payroll file holds approved hours that still match the punches, and says what it left out.</summary>
public class PayrollExportServiceTests : IDisposable
{
    private const int Ana = 5, Boss = 9;
    private const int Trim = 13;
    private readonly WorkedTimeWorld _w = new();

    public PayrollExportServiceTests()
    {
        _w.Person(Ana, "Ana");
        _w.Person(Boss, "Bea Boss");
        _w.Db.Persons.Local.Single(p => p.PersonId == Ana).EmployeeNumber = "00123";
        _w.Db.Areas.Add(new Area { AreaId = Trim, Name = "Trim", CompanyId = CompanyId, LocationId = SiteA });
        _w.Db.CompanySettings.Single().AutoDeductBreakMinutes = 0;
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    // Monday 4 to Sunday 17 January 2027.
    private Task<PayrollExportDto> Build(PayrollShape shape = PayrollShape.Day, int? site = null, int from = 4, int to = 17,
        SiteScope? scope = null, bool seesTimeOff = true, int? own = null)
    {
        _w.Db.SaveChanges();
        return _w.Payroll().BuildAsync(CompanyId,
            new PayrollQuery(Day(1, from), Day(1, to), shape, site, scope ?? SiteScope.Everything, seesTimeOff, own));
    }

    private void Worked(int day, int from = 8, int hours = 8, int person = Ana, int? site = SiteA) =>
        _w.Worked(person, Utc(1, day, from), Utc(1, day, from).AddHours(hours), site);

    [Fact]
    public async Task OnlyApprovedDaysThatStillMatchGoIn_AndTheRestAreListedWithTheirReason()
    {
        Worked(4);
        Worked(5);
        Worked(6);
        _w.Punch(Ana, "clockin", Utc(1, 7, 8), SiteA);
        await _w.Approve(Ana, Day(1, 4), Boss);
        await _w.Approve(Ana, Day(1, 6), Boss);
        _w.Worked(Ana, Utc(1, 6, 18), Utc(1, 6, 19), SiteA); // after the approval

        var file = await Build();

        var row = Assert.Single(file.Rows);
        Assert.Equal(("00123", "Ana", Day(1, 4), 8m, 0m, "Bea Boss"), (row.EmployeeNumber, row.EmployeeName, row.Date!.Value, row.RegularHours, row.OvertimeHours, row.ApprovedBy));
        Assert.Equal(new[] { (Day(1, 5), "waiting"), (Day(1, 6), "changed"), (Day(1, 7), "missing-clock-out") },
            file.LeftOut.Select(d => (d.Day, d.Reason)));
        Assert.All(file.LeftOut, d => Assert.Equal((Ana, "Ana"), (d.PersonId, d.PersonName)));
        Assert.Equal((1, 8m), (file.People, file.RegularHours));
    }

    [Fact]
    public async Task ADayStillBeingWorked_IsLeftOutAsOpen()
    {
        _w.NowIs(Utc(1, 8, 12));
        _w.Punch(Ana, "clockin", Utc(1, 8, 8), SiteA);

        var file = await Build();

        Assert.Equal("open", Assert.Single(file.LeftOut).Reason);
        Assert.True(file.PeriodNotOver);
    }

    [Fact]
    public async Task AnApprovedDayWhosePunchesAreGone_IsSaidToHaveChanged()
    {
        Worked(4);
        await _w.Approve(Ana, Day(1, 4));
        _w.Db.ShiftEvents.RemoveRange(_w.Db.ShiftEvents);

        var file = await Build();

        Assert.Empty(file.Rows);
        Assert.Equal((Day(1, 4), "changed"), (Assert.Single(file.LeftOut).Day, file.LeftOut[0].Reason));
    }

    [Fact]
    public async Task DaysNotToBePaid_AreOutAndCountedApart()
    {
        Worked(4);
        _w.Db.ShiftSummaryApprovals.Add(new ShiftSummaryApproval { CompanyId = CompanyId, PersonId = Ana, Day = new DateTime(2027, 1, 4), Status = "avoid" });

        var file = await Build();

        Assert.Empty(file.Rows);
        Assert.Empty(file.LeftOut);
        Assert.Equal((1, 8m), (file.AvoidedDays, file.AvoidedHours));
    }

    [Fact]
    public async Task HoursCarryTheCostCodeOfEachAreaWorked()
    {
        _w.CostCode(1, "07-500", "Roofing", AreaA);
        _w.CostCode(2, "06-200", "Trim", Trim);
        _w.Schedule(Ana, Wall(1, 4, 7), Wall(1, 4, 11), SiteA, AreaA);
        _w.Schedule(Ana, Wall(1, 4, 12), Wall(1, 4, 17), SiteA, Trim);
        Worked(4, 7, 4);
        Worked(4, 12, 5);
        Worked(5); // nothing planned: no area
        await _w.Approve(Ana, Day(1, 4));
        await _w.Approve(Ana, Day(1, 5));

        var file = await Build();

        Assert.Equal(new[] { (Day(1, 4), "06-200", "Trim", 5m), (Day(1, 4), "07-500", "Roofing", 4m), (Day(1, 5), "", "", 8m) },
            file.Rows.Select(r => (r.Date!.Value, r.CostCode, r.CostCodeName, r.RegularHours)));
        Assert.All(file.Rows, r => Assert.Equal("1633 Broadway", r.Site));
        Assert.Equal(8m, file.HoursWithoutCostCode);
    }

    [Fact]
    public async Task OvertimeFollowsTheShiftItWasWorkedIn_AndTotalsAddTheDaysUp()
    {
        _w.CostCode(1, "07-500", "Roofing", AreaA);
        _w.CostCode(2, "06-200", "Trim", Trim);
        for (var day = 4; day <= 8; day++)
        {
            _w.Schedule(Ana, Wall(1, day, 7), Wall(1, day, 16), SiteA, day == 8 ? Trim : AreaA);
            Worked(day, 7, 9);
            await _w.Approve(Ana, Day(1, day));
        }

        var days = await Build();
        var totals = await Build(PayrollShape.Totals);

        var friday = days.Rows.Single(r => r.Date == Day(1, 8));
        Assert.Equal((4m, 5m), (friday.RegularHours, friday.OvertimeHours));
        Assert.Equal(new[] { ("06-200", 4m, 5m), ("07-500", 36m, 0m) }, totals.Rows.Select(r => (r.CostCode, r.RegularHours, r.OvertimeHours)));
        Assert.All(totals.Rows, r => Assert.Null(r.Date));
        Assert.Equal((40m, 5m), (totals.RegularHours, totals.OvertimeHours));
    }

    [Fact]
    public async Task ADayLeftOutStillUsesUpTheWeek_AndTheFileSaysItsOvertimeMayMove()
    {
        for (var day = 4; day <= 8; day++) Worked(day, 7, 9);
        await _w.Approve(Ana, Day(1, 8));

        var file = await Build();

        Assert.Equal((4m, 5m), (file.RegularHours, file.OvertimeHours));
        Assert.True(file.OvertimeMayChange);
    }

    [Fact]
    public async Task TheWeekCountsFromBeforeThePeriod()
    {
        for (var day = 4; day <= 8; day++)
        {
            Worked(day, 7, 9);
            await _w.Approve(Ana, Day(1, day));
        }

        var file = await Build(from: 8);

        Assert.Equal((4m, 5m), (file.RegularHours, file.OvertimeHours));
        Assert.False(file.OvertimeMayChange);
    }

    [Fact]
    public async Task APersonsRowsAddUpExactlyToTheirRoundedTotal()
    {
        for (var day = 4; day <= 6; day++)
        {
            _w.Worked(Ana, Utc(1, day, 8), Utc(1, day, 8, 10), SiteA);
            await _w.Approve(Ana, Day(1, day));
        }

        var file = await Build();

        Assert.Equal(new[] { 0.17m, 0.17m, 0.16m }, file.Rows.Select(r => r.RegularHours));
        Assert.Equal(0.50m, file.RegularHours);
        Assert.Equal(0.50m, Assert.Single((await Build(PayrollShape.Totals)).Rows).RegularHours);
    }

    private TimeOffRequest Off(int id, string type, int from, int to, string status = "Approved", decimal? hours = null)
    {
        var request = new TimeOffRequest
        {
            TimeOffRequestId = id, CompanyId = CompanyId, PersonId = Ana, Type = type, Status = status, ApprovedBy = Boss,
            StartDate = Wall(1, from, 0), EndDate = Wall(1, to, 0),
            HoursRequested = hours ?? Enumerable.Range(from, to - from + 1).Count(d => Day(1, d).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) * 8,
        };
        _w.Db.TimeOffRequests.Add(request);
        return request;
    }

    [Fact]
    public async Task PaidTimeOffCountsOnlyItsWeekdaysInsideThePeriod()
    {
        Off(1, "Vacation", 1, 12); // Friday 1 to Tuesday 12

        var file = await Build(from: 8, to: 11);

        Assert.Equal(new[] { (Day(1, 8), 8m, "Vacation", "Bea Boss"), (Day(1, 11), 8m, "Vacation", "Bea Boss") },
            file.Rows.Select(r => (r.Date!.Value, r.TimeOffHours, r.TimeOffType, r.ApprovedBy)));
        Assert.All(file.Rows, r => Assert.Equal((0m, 0m, "", ""), (r.RegularHours, r.OvertimeHours, r.CostCode, r.Site)));
        Assert.Equal(16m, file.TimeOffHours);
        var total = Assert.Single((await Build(PayrollShape.Totals, from: 8, to: 11)).Rows);
        Assert.Equal((16m, "Vacation"), (total.TimeOffHours, total.TimeOffType));
    }

    [Theory]
    [InlineData("Sick", "not-paid-setting")]
    [InlineData("Personal", "not-paid-setting")]
    [InlineData("Unpaid", "unpaid")]
    public async Task TimeOffNotMarkedAsPaid_IsNotInTheFile_AndIsListed(string type, string reason)
    {
        Off(1, type, 4, 5);

        var file = await Build();

        Assert.Empty(file.Rows);
        var left = Assert.Single(file.TimeOffNotIncluded);
        Assert.Equal((Ana, type, reason, Day(1, 4), Day(1, 5)), (left.PersonId, left.Type, left.Reason, left.From, left.To));
    }

    [Fact]
    public async Task TheCompanySaysWhichTimeOffIsPaid_AndTheFileSaysWhichItUsed()
    {
        Off(1, "Sick", 4, 4);
        Off(2, "Vacation", 5, 5);
        var before = await Build();
        Assert.Equal(new[] { "Vacation", "PTO" }, before.PaidTimeOffTypes);
        Assert.Equal("Vacation", Assert.Single(before.Rows).TimeOffType);

        _w.Db.CompanySettings.Single().PaidTimeOffTypes = "Sick";
        var after = await Build();

        Assert.Equal(new[] { "Sick" }, after.PaidTimeOffTypes);
        Assert.Equal("Sick", Assert.Single(after.Rows).TimeOffType);
        Assert.Equal(("Vacation", "not-paid-setting"), (after.TimeOffNotIncluded[0].Type, after.TimeOffNotIncluded[0].Reason));
        Assert.NotEqual(before.Fingerprint, after.Fingerprint);
    }

    [Fact]
    public async Task TimeOffNotApproved_IsNotInTheFile()
    {
        Off(1, "PTO", 4, 5, "Pending");
        Off(2, "PTO", 6, 6, "Cancelled");

        Assert.Empty((await Build()).Rows);
    }

    [Fact]
    public async Task APartOfADayCountsItsOwnHours()
    {
        var part = Off(1, "PTO", 4, 4, hours: 3);
        (part.IsPartialDay, part.PartialStartTime, part.PartialEndTime) = (true, TimeSpan.FromHours(9), TimeSpan.FromHours(12));

        Assert.Equal(3m, Assert.Single((await Build()).Rows).TimeOffHours);
    }

    [Fact]
    public async Task HoursThatCannotBeSplit_AreListedAndNotGuessed()
    {
        Off(1, "PTO", 4, 8, hours: 30); // not 8 a weekday

        var whole = await Build();
        var crossing = await Build(from: 6);

        Assert.Equal(30m, whole.TimeOffHours);
        Assert.Empty(crossing.Rows);
        Assert.Equal("hours-unknown", Assert.Single(crossing.TimeOffNotIncluded).Reason);
    }

    [Fact]
    public async Task SomebodyWhoMayNotSeeTimeOff_GetsOnlyTheirOwn_AndIsToldSo()
    {
        Off(1, "PTO", 4, 4);

        var other = await Build(seesTimeOff: false, own: Boss);
        var mine = await Build(seesTimeOff: false, own: Ana);

        Assert.Empty(other.Rows);
        Assert.Empty(other.TimeOffNotIncluded);
        Assert.True(other.TimeOffHidden);
        Assert.Equal(8m, mine.TimeOffHours);
    }

    [Fact]
    public async Task OneSiteAsked_HoldsThatSiteOnly_NoTimeOff_AndSaysItIsPartial()
    {
        Worked(4, 8, 4);
        Worked(4, 13, 4, site: SiteB);
        Off(1, "PTO", 5, 5);
        await _w.Approve(Ana, Day(1, 4));

        var file = await Build(site: SiteB);

        Assert.Equal("145 Broome St", Assert.Single(file.Rows).Site);
        Assert.True(file.Partial);
    }

    [Fact]
    public async Task ALimitedMember_GetsOnlyWhatTheySee()
    {
        _w.Person(6, "Bo");
        Worked(4);
        Worked(4, person: 6, site: SiteB);
        await _w.Approve(Ana, Day(1, 4));
        await _w.Approve(6, Day(1, 4));
        var scope = new SiteScope { Limited = true, Sites = new HashSet<int> { SiteA }, People = new HashSet<int> { Ana, Boss }, PersonId = Boss };

        var file = await Build(scope: scope);

        Assert.Equal("Ana", Assert.Single(file.Rows).EmployeeName);
        Assert.True(file.Partial);
    }

    [Fact]
    public async Task SomebodyWhoDeletedTheirAccount_StillHasNameAndNumber_AndSamplePeopleAreLeftOut()
    {
        var ana = _w.Db.Persons.Single(p => p.PersonId == Ana);
        (ana.Status, ana.ErasedAt, ana.Email) = ("Inactive", Utc(1, 20, 0), "");
        _w.Person(7, "Sample Sam");
        _w.Db.Persons.Local.Single(p => p.PersonId == 7).IsSandbox = true;
        Worked(4);
        Worked(4, person: 7);
        await _w.Approve(Ana, Day(1, 4));
        await _w.Approve(7, Day(1, 4));

        var file = await Build();

        Assert.Equal(("00123", "Ana"), (Assert.Single(file.Rows).EmployeeNumber, file.Rows[0].EmployeeName));
        Assert.Equal(1, file.SamplePeopleLeftOut);
    }

    [Fact]
    public async Task PeopleWithoutANumberAreNamed_AndWorkOnAPaidDayOffIsCounted()
    {
        _w.Person(6, "Bo");
        Worked(4, person: 6);
        await _w.Approve(6, Day(1, 4));
        Worked(5);
        await _w.Approve(Ana, Day(1, 5));
        Off(1, "PTO", 5, 5);

        var file = await Build();

        Assert.Equal((6, "Bo"), (Assert.Single(file.WithoutEmployeeNumber).PersonId, file.WithoutEmployeeNumber[0].PersonName));
        Assert.Equal(1, file.WorkedOnTimeOff);
        Assert.Equal(2, file.People);
    }

    [Fact]
    public async Task AnApprovedDayThatComesToNothing_IsListedWithWhy()
    {
        _w.Db.CompanySettings.Single().AutoDeductBreakMinutes = 30;
        _w.Worked(Ana, Utc(1, 4, 8), Utc(1, 4, 8, 25), SiteA);
        _w.Punch(Ana, "clockin", Utc(1, 5, 8), SiteA);
        _w.Punch(Ana, "break_start", Utc(1, 5, 8), SiteA);
        _w.Punch(Ana, "break_end", Utc(1, 5, 9), SiteA);
        _w.Punch(Ana, "clockout", Utc(1, 5, 9), SiteA);
        await _w.Approve(Ana, Day(1, 4), Boss);
        await _w.Approve(Ana, Day(1, 5), Boss);

        var file = await Build();

        Assert.Empty(file.Rows);
        Assert.Equal(new[] { (Day(1, 4), "break-took-all"), (Day(1, 5), "no-hours") }, file.LeftOut.Select(d => (d.Day, d.Reason)));
    }

    [Fact]
    public async Task ShiftsThatLostTheAutomaticBreakAreCounted_WithTheTimeTaken()
    {
        _w.Db.CompanySettings.Single().AutoDeductBreakMinutes = 30;
        Worked(4, 8, 4);
        Worked(4, 13, 4);
        _w.Worked(Ana, Utc(1, 5, 8), Utc(1, 5, 8, 20), SiteA);
        await _w.Approve(Ana, Day(1, 4));
        await _w.Approve(Ana, Day(1, 5));
        Worked(6); // waiting: not in the file, so not counted

        var file = await Build();

        Assert.Equal((3, 1.33m), (file.AutoBreakShifts, file.AutoBreakHours));
    }

    [Fact]
    public async Task TheFingerprintStaysWhileNothingChanges_AndMovesWithTheFile()
    {
        Worked(4);
        await _w.Approve(Ana, Day(1, 4));

        var first = await Build();
        var again = await Build();
        _w.Db.Persons.Single(p => p.PersonId == Ana).EmployeeNumber = "00999";
        var renumbered = await Build();
        Worked(5); // only a warning changes
        var warned = await Build();

        Assert.NotEqual("", first.Fingerprint);
        Assert.Equal(first.Fingerprint, again.Fingerprint);
        Assert.NotEqual(first.Fingerprint, renumbered.Fingerprint);
        Assert.NotEqual(renumbered.Fingerprint, warned.Fingerprint);
    }

    [Fact]
    public async Task WorkStillWaitingOnAPaidDayOffIsFlaggedToo()
    {
        Worked(5);
        Off(1, "PTO", 5, 5);

        Assert.Equal(1, (await Build()).WorkedOnTimeOff);
    }

    [Fact]
    public async Task ADownloadThatIsNotWhatWasPreviewedIsRefused()
    {
        Worked(4);
        await _w.Approve(Ana, Day(1, 4));
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync(AuthorizationResult.Success());
        var controller = new PayrollExportController(_w.Payroll(), new ActingPersonService(_w.Db), authorization.Object, _w.Db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        Task<IActionResult> Download(string? fingerprint) =>
            controller.Download(CompanyId, Day(1, 4), Day(1, 17), "day", null, fingerprint);

        var seen = (PayrollExportDto)((OkObjectResult)await controller.Preview(CompanyId, Day(1, 4), Day(1, 17), "day", null)).Value!;
        var same = await Download(seen.Fingerprint);
        Worked(5);
        await _w.Approve(Ana, Day(1, 5));
        var changed = await Download(seen.Fingerprint);

        Assert.IsType<FileContentResult>(same);
        Assert.IsType<ConflictObjectResult>(changed);
    }

    [Theory]
    [InlineData(5, 4)]
    [InlineData(1, 120)]
    public async Task ARangeBackwardsOrTooLong_IsRefused(int from, int length)
    {
        var start = new DateOnly(2027, 1, from);
        var query = new PayrollQuery(start, start.AddDays(length - from - 1), PayrollShape.Day, null, SiteScope.Everything, true, null);

        await Assert.ThrowsAsync<ArgumentException>(() => _w.Payroll().BuildAsync(CompanyId, query));
    }

    private void Reported(string type, DateTime at, DateTime? start = null, DateTime? end = null, int person = Ana, string? details = null) =>
        _w.Db.ShiftEvents.Add(new ShiftEvent
        {
            EventLogId = Guid.NewGuid(), CompanyId = CompanyId, PersonId = person, EventType = type, EventDate = at,
            EventObject = details ?? (start == null ? null : $"{{\"start\":\"{start:yyyy-MM-ddTHH:mm:ss}Z\",\"end\":\"{end:yyyy-MM-ddTHH:mm:ss}Z\"}}"),
        });

    [Theory]
    [InlineData("Vacation,PTO")]
    [InlineData("Vacation,Sick,PTO,Personal")]
    public async Task DaysReportedWithoutAnApprovedRequest_AreListed_WhateverIsPaid(string paid)
    {
        _w.Db.CompanySettings.Single().PaidTimeOffTypes = paid;
        Reported("sick", Utc(1, 6, 12), Utc(1, 6, 12), Utc(1, 8, 12));
        Off(1, "Sick", Day(1, 7), Day(1, 7), "Approved", 8);
        Reported("timeoff", Utc(1, 12, 12));
        // Told after the period was over, about its last day and the next one.
        Reported("sick", Utc(2, 3, 12), Utc(1, 17, 12), Utc(1, 18, 12));
        // The event an approved request leaves behind is the request, not a report.
        Reported("timeoff", Utc(1, 13, 12), details: "{\"timeOffRequestId\":99}");

        var file = await Build();

        Assert.Equal(new[]
            {
                ("sick-no-request", "Sick", Day(1, 6), Day(1, 6)),
                ("sick-no-request", "Sick", Day(1, 8), Day(1, 8)),
                ("off-no-request", "TimeOff", Day(1, 12), Day(1, 12)),
                ("sick-no-request", "Sick", Day(1, 17), Day(1, 17)),
            },
            file.TimeOffNotIncluded.Where(t => t.Reason.EndsWith("-no-request")).OrderBy(t => t.From).Select(t => (t.Reason, t.Type, t.From, t.To)));
        Assert.All(file.TimeOffNotIncluded, t => Assert.Equal((Ana, "Ana"), (t.PersonId, t.PersonName)));
    }

    [Fact]
    public async Task ReportedDays_AreSeenByThoseWhoSeeTimeOff()
    {
        Reported("sick", Utc(1, 6, 12));

        Assert.Empty((await Build(seesTimeOff: false)).TimeOffNotIncluded);
        Assert.Empty((await Build(site: SiteA)).TimeOffNotIncluded);
        Assert.Single((await Build(seesTimeOff: false, own: Ana)).TimeOffNotIncluded);
    }
}
