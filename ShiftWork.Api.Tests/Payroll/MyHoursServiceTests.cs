using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Payroll;

/// <summary>What the person sees of their own hours is what the company sees.</summary>
public class MyHoursServiceTests : IDisposable
{
    private const int Ana = 5;
    private readonly WorkedTimeWorld _w = new();

    public MyHoursServiceTests()
    {
        _w.Person(Ana, "Ana");
        _w.Person(6, "Bo");
        _w.Db.Persons.Local.Single(p => p.PersonId == Ana).EmployeeNumber = "00123";
        // Friday 15 January 2027, noon in New York. Weeks start on Sunday; pay periods are weekly.
        _w.Clock.SetUtcNow(new DateTimeOffset(Utc(1, 15, 12), TimeSpan.Zero));
        _w.Db.CompanySettings.Single().PayrollPeriod = "Weekly";
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private async Task<MyHoursDto> Get()
    {
        await _w.Db.SaveChangesAsync();
        return await _w.MyHours().GetAsync(CompanyId, Ana);
    }

    [Fact]
    public async Task EachDaySaysWhereItStands_AndTheHoursAreAfterBreaks()
    {
        _w.Worked(Ana, Utc(1, 11, 8), Utc(1, 11, 17), SiteA);
        _w.Worked(Ana, Utc(1, 12, 8), Utc(1, 12, 17), SiteA);
        _w.Punch(Ana, "clockin", Utc(1, 13, 8), SiteA);
        _w.Worked(Ana, Utc(1, 14, 8), Utc(1, 14, 17), SiteA);
        _w.Punch(Ana, "clockin", Utc(1, 15, 8), SiteA);
        _w.Worked(6, Utc(1, 11, 8), Utc(1, 11, 17), SiteA);
        await _w.Approve(Ana, Day(1, 11));
        _w.Db.ShiftSummaryApprovals.Add(new ShiftSummaryApproval { CompanyId = CompanyId, PersonId = Ana, Day = new DateTime(2027, 1, 14), Status = "avoid" });

        var mine = await Get();

        Assert.Equal("00123", mine.EmployeeNumber);
        var week = mine.Current;
        Assert.Equal((Day(1, 10), Day(1, 16)), (week.Start, week.End));
        Assert.Equal(new[] { (Day(1, 11), "approved", 8.5m), (Day(1, 12), "waiting", 8.5m), (Day(1, 13), "fix", 0m), (Day(1, 14), "not_paid", 8.5m), (Day(1, 15), "working", 0m) },
            week.Days.Select(d => (d.Day, d.Status, d.Worked)));
        Assert.All(week.Days.Where(d => d.Worked > 0), d => Assert.Equal(30, d.BreakMinutes));
        Assert.Equal((17m, 8.5m, 8.5m, 17m, 0m), (week.Worked, week.Approved, week.Waiting, week.Regular, week.Overtime));
        Assert.Equal((week.Start, week.Worked), (mine.Week.Start, mine.Week.Worked));
        Assert.Equal((Day(1, 3), Day(1, 9), 0m), (mine.Previous.Start, mine.Previous.End, mine.Previous.Worked));
    }

    [Fact]
    public async Task ADayChangedAfterApproval_WaitsAgain()
    {
        _w.Worked(Ana, Utc(1, 11, 8), Utc(1, 11, 17), SiteA);
        await _w.Approve(Ana, Day(1, 11));
        _w.Worked(Ana, Utc(1, 11, 18), Utc(1, 11, 19), SiteA);

        var day = Assert.Single((await Get()).Current.Days);

        Assert.Equal(("waiting", 9m), (day.Status, day.Worked));
    }

    [Fact]
    public async Task OvertimeAndRoundingAreThoseOfThePayrollFile()
    {
        for (var day = 4; day <= 8; day++)
        {
            _w.Worked(Ana, Utc(1, day, 7), Utc(1, day, 16, 40), SiteA);
            await _w.Approve(Ana, Day(1, day));
        }

        var previous = (await Get()).Previous;

        Assert.Equal((45.83m, 40m, 5.83m, 45.83m), (previous.Worked, previous.Regular, previous.Overtime, previous.Approved));
        Assert.Equal(previous.Worked, previous.Days.Sum(d => d.Worked));
    }
}
