using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.WorkedTime;

public class PayPeriodTests
{
    private static string Text(PayPeriod p) => $"{p.Start:yyyy-MM-dd} {p.End:yyyy-MM-dd}";

    [Theory]
    [InlineData("Weekly", DayOfWeek.Sunday, "2027-01-09", "2027-01-03 2027-01-09")]
    [InlineData("Weekly", DayOfWeek.Monday, "2027-01-10", "2027-01-04 2027-01-10")]
    [InlineData("SemiMonthly", DayOfWeek.Sunday, "2027-02-15", "2027-02-01 2027-02-15")]
    [InlineData("SemiMonthly", DayOfWeek.Sunday, "2027-02-16", "2027-02-16 2027-02-28")]
    [InlineData("Monthly", DayOfWeek.Sunday, "2028-02-10", "2028-02-01 2028-02-29")]
    public void ContainsTheDay(string kind, DayOfWeek first, string day, string expected) =>
        Assert.Equal(expected, Text(PayPeriod.Containing(DateOnly.Parse(day), kind, first, null)));

    [Theory]
    [InlineData("2027-01-04", "2027-01-04 2027-01-17")]
    [InlineData("2027-01-17", "2027-01-04 2027-01-17")]
    [InlineData("2027-01-18", "2027-01-18 2027-01-31")]
    [InlineData("2026-12-22", "2026-12-21 2027-01-03")] // before the day given
    public void TwoWeeks_AreCountedFromTheDayTheCompanyGave(string day, string expected) =>
        Assert.Equal(expected, Text(PayPeriod.Containing(DateOnly.Parse(day), "BiWeekly", DayOfWeek.Monday, new DateOnly(2027, 1, 4))));

    [Theory]
    [InlineData(DayOfWeek.Sunday)]
    [InlineData(DayOfWeek.Monday)]
    public void TwoWeeks_WithoutADay_StartWithTheWorkWeek(DayOfWeek first) =>
        Assert.Equal(first, PayPeriod.Containing(new DateOnly(2027, 1, 13), "BiWeekly", first, null).Start.DayOfWeek);

    [Theory]
    [InlineData("Weekly")]
    [InlineData("BiWeekly")]
    [InlineData("SemiMonthly")]
    [InlineData("Monthly")]
    public void Previous_EndsTheDayBefore(string kind)
    {
        var now = PayPeriod.Containing(new DateOnly(2027, 3, 1), kind, DayOfWeek.Sunday, null);
        Assert.Equal(now.Start.AddDays(-1), now.Previous(kind, DayOfWeek.Sunday, null).End);
    }
}
