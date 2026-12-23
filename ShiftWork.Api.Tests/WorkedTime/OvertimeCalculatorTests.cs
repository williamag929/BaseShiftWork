using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.WorkedTime;

public class OvertimeCalculatorTests
{
    // 3 January 2027 is a Sunday.
    private static readonly OvertimeRule Weekly40 = new(DayOfWeek.Sunday, 0, 40 * 60);

    private static WorkedShift Shift(int day, double hours, int person = 5, int startHour = 12, int site = 1)
    {
        var start = new DateTime(2027, 1, day, startHour, 0, 0, DateTimeKind.Utc);
        return new WorkedShift(person, new DateOnly(2027, 1, day), start, start.AddHours(hours), site, (int)(hours * 60), 0, false, false, false, WorkedShiftState.Complete);
    }

    private static double[] Hours(OvertimeRule rule, params WorkedShift[] shifts)
    {
        var result = OvertimeCalculator.Calculate(shifts, rule);
        return shifts.Select(s => result[s] / 60d).ToArray();
    }

    [Fact]
    public void HoursPastForty_AreOvertime_AndFallOnTheLastDaysWorked() =>
        Assert.Equal(new double[] { 0, 0, 0, 0, 5, 8 },
            Hours(Weekly40, Shift(4, 9), Shift(5, 9), Shift(6, 9), Shift(7, 9), Shift(8, 9), Shift(9, 8)));

    [Fact]
    public void ExactlyForty_HasNoOvertime() =>
        Assert.All(Hours(Weekly40, Shift(4, 10), Shift(5, 10), Shift(6, 10), Shift(7, 10)), h => Assert.Equal(0, h));

    [Fact]
    public void ALongDay_IsNotOvertime_WithoutADailyLimit() =>
        Assert.Equal(new double[] { 0 }, Hours(Weekly40, Shift(4, 14)));

    [Fact]
    public void ADailyLimit_CountsTheRestOfThatDay_AtEverySite() =>
        Assert.Equal(new double[] { 0, 2 },
            Hours(Weekly40 with { DailyMinutes = 480 }, Shift(4, 5, startHour: 8), Shift(4, 5, startHour: 14, site: 2)));

    [Fact]
    public void AnHourIsNeverOvertimeTwice()
    {
        // Five days of 10 with a limit of 8: 10 daily hours, and the 40 left are exactly the week.
        var hours = Hours(Weekly40 with { DailyMinutes = 480 }, Shift(4, 10), Shift(5, 10), Shift(6, 10), Shift(7, 10), Shift(8, 10));
        Assert.Equal(new double[] { 2, 2, 2, 2, 2 }, hours);
    }

    [Theory]
    [InlineData(DayOfWeek.Sunday, 0)]   // Saturday 9 and Sunday 10 are in different weeks
    [InlineData(DayOfWeek.Monday, 6)]   // same week
    public void TheWeekStartsWhenTheCompanySays(DayOfWeek first, double sundayOvertime)
    {
        var hours = Hours(Weekly40 with { FirstDay = first }, Shift(5, 10), Shift(6, 10), Shift(7, 10), Shift(8, 10), Shift(10, 6));
        Assert.Equal(sundayOvertime, hours[^1]);
    }

    [Fact]
    public void EachPersonHasTheirOwnWeek() =>
        Assert.Equal(new double[] { 0, 0 }, Hours(Weekly40, Shift(4, 23), Shift(4, 23, person: 6)));

    [Fact]
    public void Zero_TurnsALimitOff() =>
        Assert.Equal(new double[] { 0, 0, 0 }, Hours(new OvertimeRule(DayOfWeek.Sunday, 0, 0), Shift(4, 20), Shift(5, 20), Shift(6, 20)));

    [Fact]
    public void TheOrderOfTheList_DoesNotMatter()
    {
        var late = Shift(8, 10);
        var result = OvertimeCalculator.Calculate(new[] { late, Shift(7, 10), Shift(6, 10), Shift(5, 10), Shift(4, 10) }, Weekly40);
        Assert.Equal(600, result[late]);
    }
}
