using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.WorkedTime;

public class WorkedTimeCalculatorTests
{
    private static readonly TimeZoneInfo Ny = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly DateTime LongAfter = new(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static DateTime Local(int y, int m, int d, int h, int min = 0) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(y, m, d, h, min, 0, DateTimeKind.Unspecified), Ny);

    private static DateTime Jan(int d, int h, int min = 0) => Local(2027, 1, d, h, min);

    private static Punch P(string type, DateTime atUtc, int person = 1) => new(Guid.NewGuid(), person, type, atUtc, null, false, false);
    private static Punch In(DateTime at) => P("clockin", at);
    private static Punch Out(DateTime at) => P("clockout", at);

    private static IReadOnlyList<WorkedShift> Calc(DateTime nowUtc, params Punch[] punches) =>
        WorkedTimeCalculator.Calculate(punches, _ => Ny, 30, TimeSpan.FromHours(12), nowUtc);

    private static WorkedShift One(params Punch[] punches) => Assert.Single(Calc(LongAfter, punches));

    [Fact]
    public void DayShift()
    {
        var shift = One(In(Jan(5, 7)), Out(Jan(5, 15, 30)));
        Assert.Equal(480, shift.WorkedMinutes);
        Assert.Equal(30, shift.BreakMinutes);
        Assert.True(shift.BreakAutoDeducted);
        Assert.Equal(WorkedShiftState.Complete, shift.State);
        Assert.Equal(new DateOnly(2027, 1, 5), shift.Day);
    }

    [Fact]
    public void EveningShift_StaysOnOneDay()
    {
        var shift = One(In(Jan(5, 14)), Out(Jan(5, 22)));
        Assert.Equal(new DateOnly(2027, 1, 5), shift.Day);
        Assert.Equal(450, shift.WorkedMinutes);
    }

    [Fact]
    public void Overnight_BelongsToStartDay()
    {
        var shift = One(In(Jan(5, 22)), Out(Jan(6, 6)));
        Assert.Equal(new DateOnly(2027, 1, 5), shift.Day);
        Assert.Equal(450, shift.WorkedMinutes);
    }

    [Fact]
    public void SplitShift()
    {
        var shifts = Calc(LongAfter, In(Jan(5, 7)), Out(Jan(5, 11)), In(Jan(5, 13)), Out(Jan(5, 17)));
        Assert.Equal(new[] { 210, 210 }, shifts.Select(s => s.WorkedMinutes));
    }

    [Fact]
    public void RecordedBreak_ReplacesAutoBreak()
    {
        var shift = One(In(Jan(5, 7)), P("break_start", Jan(5, 12)), P("break_end", Jan(5, 12, 45)), Out(Jan(5, 15, 30)));
        Assert.Equal(465, shift.WorkedMinutes);
        Assert.Equal(45, shift.BreakMinutes);
        Assert.False(shift.BreakAutoDeducted);
    }

    [Fact]
    public void BreakStartedTwice_UsesTheLastStart()
    {
        var shift = One(In(Jan(5, 7)), P("break_start", Jan(5, 9)), P("break_start", Jan(5, 12)), P("break_end", Jan(5, 12, 30)), Out(Jan(5, 15, 30)));
        Assert.Equal((30, 480), (shift.BreakMinutes, shift.WorkedMinutes));
    }

    [Fact]
    public void UnpairedBreakStart_IsIgnored()
    {
        var shift = One(In(Jan(5, 7)), P("break_start", Jan(5, 12)), Out(Jan(5, 15, 30)));
        Assert.Equal(480, shift.WorkedMinutes);
        Assert.True(shift.BreakAutoDeducted);
    }

    [Fact]
    public void SpringForward() =>
        Assert.Equal(390, One(In(Local(2027, 3, 13, 22)), Out(Local(2027, 3, 14, 6))).WorkedMinutes);

    [Fact]
    public void FallBack() =>
        Assert.Equal(510, One(In(Local(2027, 11, 6, 22)), Out(Local(2027, 11, 7, 6))).WorkedMinutes);

    [Fact]
    public void StillWorking_IsOpen()
    {
        var shift = Assert.Single(Calc(Jan(5, 10), In(Jan(5, 7))));
        Assert.Equal(WorkedShiftState.Open, shift.State);
        Assert.Equal(0, shift.WorkedMinutes);
    }

    [Fact]
    public void ForgottenClockOut() =>
        Assert.Equal(WorkedShiftState.MissingClockOut, Assert.Single(Calc(Jan(6, 10), In(Jan(5, 7)))).State);

    [Fact]
    public void OutDaysLater_IsNotOneShift()
    {
        var shifts = Calc(LongAfter, In(Jan(4, 7)), Out(Jan(8, 15)));
        Assert.Equal(new[] { WorkedShiftState.MissingClockOut, WorkedShiftState.MissingClockIn }, shifts.Select(s => s.State));
        Assert.Equal(new[] { new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 8) }, shifts.Select(s => s.Day));
        Assert.All(shifts, s => Assert.Equal(0, s.WorkedMinutes));
    }

    [Fact]
    public void TwoClockIns()
    {
        var shifts = Calc(LongAfter, In(Jan(5, 7)), In(Jan(5, 7, 5)), Out(Jan(5, 15, 30)));
        Assert.Equal(WorkedShiftState.MissingClockOut, shifts[0].State);
        Assert.Equal(475, shifts[1].WorkedMinutes);
    }

    [Fact]
    public void UnorderedInput() =>
        Assert.Equal(480, One(Out(Jan(5, 15, 30)), In(Jan(5, 7))).WorkedMinutes);

    [Fact]
    public void MixedSpelling() =>
        Assert.Equal(480, One(P("ClockIn", Jan(5, 7)), P("clock_out", Jan(5, 15, 30))).WorkedMinutes);

    [Fact]
    public void ShorterThanBreak() =>
        Assert.Equal(0, One(In(Jan(5, 7)), Out(Jan(5, 7, 10))).WorkedMinutes);

    [Fact]
    public void OutAndInAtTheSameInstant_AreTwoShifts()
    {
        var shifts = Calc(LongAfter, In(Jan(5, 7)), In(Jan(5, 12)), Out(Jan(5, 12)), Out(Jan(5, 16)));
        Assert.All(shifts, s => Assert.Equal(WorkedShiftState.Complete, s.State));
        Assert.Equal(2, shifts.Count);
    }

    [Fact]
    public void PeopleAreNotMixed()
    {
        var shifts = Calc(LongAfter, P("clockin", Jan(5, 7), 1), P("clockin", Jan(5, 8), 2), P("clockout", Jan(5, 15), 1), P("clockout", Jan(5, 16), 2));
        Assert.All(shifts, s => Assert.Equal(450, s.WorkedMinutes));
    }

    [Fact]
    public void DatabaseDatesWithoutAKind_AreReadAsUtc()
    {
        var inAt = DateTime.SpecifyKind(Jan(5, 22), DateTimeKind.Unspecified);
        var outAt = DateTime.SpecifyKind(Jan(6, 6), DateTimeKind.Unspecified);
        Assert.Equal(new DateOnly(2027, 1, 5), One(In(inAt), Out(outAt)).Day);
    }
}
