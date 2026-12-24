using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.TimeOff;

public class TimeOffDecisionServiceTests : IDisposable
{
    private static readonly ActingPerson Manager = new(9, "cu-9");
    private readonly WorkedTimeWorld _w = new();
    private readonly Mock<IPtoService> _pto = new();

    public TimeOffDecisionServiceTests()
    {
        _w.Person(5, "Ana");
        _pto.Setup(p => p.ApplyTimeOff(CompanyId, 5, It.IsAny<decimal>(), It.IsAny<string>())).ReturnsAsync((40m, 16m));
    }

    public void Dispose() => _w.Dispose();

    private TimeOffDecisionService Sut(ShiftWork.Api.Data.ShiftWorkContext? db = null) =>
        new(db ?? _w.Db, _pto.Object, new CompanyTimeZoneService(_w.Db), _w.Clock, NullLogger<TimeOffDecisionService>.Instance);

    private async Task Request(DateTime start, DateTime end, string type = "PTO", decimal? hours = null)
    {
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 1, CompanyId = CompanyId, PersonId = 5, Type = type, StartDate = start, EndDate = end, HoursRequested = hours });
        await _w.Db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task AnApprovalWaitsForAnotherOfTheSamePerson()
    {
        await Request(Wall(1, 4, 0), Wall(1, 4, 0));
        await using var other = _w.NewContext();
        await using var held = await other.Database.BeginTransactionAsync();
        await other.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"time-off|{CompanyId}|5"}, 0))");
        await using var db = _w.NewContext();

        var deciding = Sut(db).DecideAsync(CompanyId, 1, true, null, Manager);
        var waited = await Task.WhenAny(deciding, Task.Delay(1500)) != deciding;
        // What the holder of the lock approves is seen once it lets go.
        other.TimeOffRequests.Add(new TimeOffRequest
        {
            TimeOffRequestId = 2, CompanyId = CompanyId, PersonId = 5, Type = "PTO", Status = "Approved", StartDate = Wall(1, 4, 0), EndDate = Wall(1, 4, 0),
        });
        await other.SaveChangesAsync();
        await held.CommitAsync();

        Assert.True(waited);
        Assert.Equal(409, (await deciding).StatusCode);
    }

    // January 4, 2027 is a Monday.
    [Theory]
    [InlineData(5, 5, 8)]
    [InlineData(4, 6, 24)]
    [InlineData(8, 11, 16)]
    [InlineData(9, 10, 0)]
    public void Hours_AreEightPerWeekday(int from, int to, int expected) =>
        Assert.Equal(expected, Sut().CalculateHours(Wall(1, from, 0), Wall(1, to, 0), false, null, null));

    [Fact]
    public void Hours_PartialDay() =>
        Assert.Equal(3, Sut().CalculateHours(Wall(1, 5, 0), Wall(1, 5, 0), true, new TimeSpan(9, 0, 0), new TimeSpan(12, 0, 0)));

    [Fact]
    public void Hours_EndBeforeStart_Throws()
    {
        Assert.Throws<ArgumentException>(() => Sut().CalculateHours(Wall(1, 6, 0), Wall(1, 5, 0), false, null, null));
        Assert.Throws<ArgumentException>(() => Sut().CalculateHours(Wall(1, 5, 0), Wall(1, 5, 0), true, new TimeSpan(12, 0, 0), new TimeSpan(9, 0, 0)));
    }

    [Fact]
    public async Task PhoneRequestSentInTheEvening_KeepsItsOwnDay()
    {
        // Friday 8:30 PM in New York is already Saturday in UTC.
        var (start, end) = await Sut().CalendarDaysAsync(CompanyId, Utc(1, 8, 20, 30), Utc(1, 8, 20, 30));
        Assert.Equal(new DateTime(2027, 1, 8), start);
        Assert.Equal(8, Sut().CalculateHours(start, end, false, null, null));
    }

    [Fact]
    public async Task WebRequestSentAsADate_KeepsItsOwnDay()
    {
        var (start, _) = await Sut().CalendarDaysAsync(CompanyId, Wall(1, 5, 0), Wall(1, 5, 0));
        Assert.Equal(new DateTime(2027, 1, 5), start);
    }

    [Fact]
    public async Task Approve_DeductsPto_AndRecordsApprover()
    {
        await Request(Wall(1, 4, 0), Wall(1, 6, 0));

        var result = await Sut().DecideAsync(CompanyId, 1, true, "ok", Manager);

        Assert.Equal(200, result.StatusCode);
        _pto.Verify(p => p.ApplyTimeOff(CompanyId, 5, 24m, It.IsAny<string>()), Times.Once);
        await using var db = _w.NewContext();
        var saved = db.TimeOffRequests.Single();
        Assert.Equal(("Approved", 9, "cu-9", 40m, 16m), (saved.Status, saved.ApprovedBy, saved.ApprovedByCompanyUserId, saved.PtoBalanceBefore, saved.PtoBalanceAfter));
        Assert.Equal("timeoff", db.ShiftEvents.Single().EventType);
    }

    [Fact]
    public async Task Approve_WhenPtoFails_StaysPending()
    {
        _pto.Setup(p => p.ApplyTimeOff(CompanyId, 5, It.IsAny<decimal>(), It.IsAny<string>())).ThrowsAsync(new InvalidOperationException("ledger"));
        await Request(Wall(1, 5, 0), Wall(1, 5, 0));

        Assert.Equal(500, (await Sut().DecideAsync(CompanyId, 1, true, null, Manager)).StatusCode);

        await using var db = _w.NewContext();
        Assert.Equal("Pending", db.TimeOffRequests.Single().Status);
        Assert.Empty(db.ShiftEvents);
    }

    [Fact]
    public async Task Decide_AlreadyDecided_Returns409()
    {
        await Request(Wall(1, 5, 0), Wall(1, 5, 0));
        await Sut().DecideAsync(CompanyId, 1, true, null, Manager);

        Assert.Equal(409, (await Sut().DecideAsync(CompanyId, 1, false, null, Manager)).StatusCode);
        _pto.Verify(p => p.ApplyTimeOff(CompanyId, 5, It.IsAny<decimal>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Decide_AtTheSameMoment_OneWins()
    {
        await Request(Wall(1, 5, 0), Wall(1, 5, 0));
        await using var second = _w.NewContext();
        await second.TimeOffRequests.SingleAsync();

        await Sut().DecideAsync(CompanyId, 1, true, null, Manager);
        Assert.Equal(409, (await Sut(second).DecideAsync(CompanyId, 1, false, null, Manager)).StatusCode);

        await using var db = _w.NewContext();
        Assert.Equal("Approved", db.TimeOffRequests.Single().Status);
    }

    [Fact]
    public async Task Deny_DoesNotTouchPto()
    {
        await Request(Wall(1, 5, 0), Wall(1, 5, 0));

        Assert.Equal("Denied", (await Sut().DecideAsync(CompanyId, 1, false, "short staffed", Manager)).Request!.Status);

        _pto.VerifyNoOtherCalls();
        Assert.Empty(_w.Db.ShiftEvents);
    }

    [Fact]
    public async Task Approve_OldPendingRequest_RecalculatesHours()
    {
        await Request(Wall(1, 4, 0), Wall(1, 6, 0), hours: 48);
        Assert.Equal(24, (await Sut().DecideAsync(CompanyId, 1, true, null, Manager)).Request!.HoursRequested);
    }

    [Fact]
    public async Task Approve_ADayAlreadyApproved_Returns409()
    {
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 2, CompanyId = CompanyId, PersonId = 5, Type = "PTO", Status = "Approved", StartDate = Wall(1, 5, 0), EndDate = Wall(1, 5, 0) });
        await Request(Wall(1, 5, 0), Wall(1, 5, 0));

        Assert.Equal(409, (await Sut().DecideAsync(CompanyId, 1, true, null, Manager)).StatusCode);
        _pto.VerifyNoOtherCalls();
        Assert.Equal(200, (await Sut().DecideAsync(CompanyId, 1, false, null, Manager)).StatusCode);
    }

    [Fact]
    public async Task Approve_TheNextDay_IsNotAnOverlap()
    {
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 2, CompanyId = CompanyId, PersonId = 5, Type = "PTO", Status = "Approved", StartDate = Wall(1, 5, 0), EndDate = Wall(1, 5, 0) });
        await Request(Wall(1, 6, 0), Wall(1, 6, 0));
        Assert.Equal(200, (await Sut().DecideAsync(CompanyId, 1, true, null, Manager)).StatusCode);
    }

    [Fact]
    public async Task Decide_FromAnotherCompany_IsNotFound()
    {
        await Request(Wall(1, 5, 0), Wall(1, 5, 0));
        Assert.Equal(404, (await Sut().DecideAsync("88", 1, true, null, Manager)).StatusCode);
    }
}
