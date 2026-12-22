using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.ShiftEvents;

public class PunchTypesTests
{
    [Theory]
    [InlineData("ClockIn", "clockin")]
    [InlineData("clock_in", "clockin")]
    [InlineData("clockin", "clockin")]
    [InlineData("CLOCK_OUT", "clockout")]
    [InlineData("break_start", "break_start")]
    [InlineData("startBreak", "break_start")]
    [InlineData("endBreak", "break_end")]
    [InlineData("sick", "sick")]
    [InlineData(null, null)]
    public void Normalize_MapsKnownSpellings(string? raw, string? expected) =>
        Assert.Equal(expected, PunchTypes.Normalize(raw));

    [Fact]
    public void StoredVariants_AllNormalizeToAKnownType() =>
        Assert.All(PunchTypes.StoredVariants, v => Assert.Contains(PunchTypes.Normalize(v),
            new[] { PunchTypes.ClockIn, PunchTypes.ClockOut, PunchTypes.BreakStart, PunchTypes.BreakEnd }));
}
