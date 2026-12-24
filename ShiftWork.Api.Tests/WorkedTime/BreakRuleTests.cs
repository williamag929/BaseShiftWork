using AutoMapper;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

/// <summary>The automatic break: once a day, only for long days, and never back onto days already worked.</summary>
public class BreakRuleTests : IDisposable
{
    private const int Ana = 5;
    private readonly WorkedTimeWorld _w = new();

    public BreakRuleTests()
    {
        _w.Person(Ana, "Ana");
        _w.Db.CompanySettings.Local.Single().PayrollPeriod = "Monthly";
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private void Rule(DateOnly from, int minutes, bool onceADay, decimal minHours) =>
        _w.Db.BreakRuleVersions.Add(new BreakRuleVersion { CompanyId = CompanyId, EffectiveFrom = from, Minutes = minutes, OnceADay = onceADay, MinHours = minHours });

    private void Worked(int day, int from, double hours, int site = SiteA, int month = 1) =>
        _w.Worked(Ana, Utc(month, day, from), Utc(month, day, from).AddHours(hours), site);

    private async Task<List<(int Worked, int Break)>> Shifts(int day, int? site = null, int month = 1)
    {
        await _w.Db.SaveChangesAsync();
        var shifts = await _w.Service().GetAsync(CompanyId, Day(month, day), Day(month, day), Ana, site);
        return shifts.Select(s => (s.Shift.WorkedMinutes, s.Shift.BreakMinutes)).ToList();
    }

    [Fact]
    public async Task OnceADay_TakesItOnce_AndOnlyFromTheRulesDate()
    {
        Rule(Day(1, 5), 30, true, 6);
        foreach (var day in new[] { 4, 5 }) { Worked(day, 7, 4); Worked(day, 13, 4); }

        Assert.Equal(new[] { (210, 30), (210, 30) }, await Shifts(4));
        Assert.Equal(new[] { (210, 30), (240, 0) }, await Shifts(5));
    }

    [Theory]
    [InlineData(6.0, 360, 0)]
    [InlineData(6.25, 360, 15)]
    public async Task TheDayNeedsMoreThanTheMinimum(double hours, int worked, int pause)
    {
        Rule(Day(1, 1), 30, true, 6);
        Worked(4, 8, hours);

        Assert.Equal((worked, pause), Assert.Single(await Shifts(4)));
    }

    [Theory]
    [InlineData(true, 6, 360, 360)]
    [InlineData(true, 6, 361, 360)]
    [InlineData(true, 6, 380, 360)]
    [InlineData(true, 6, 390, 360)]
    [InlineData(true, 6, 391, 361)]
    [InlineData(true, 6, 480, 450)]
    [InlineData(false, 6, 361, 360)]
    [InlineData(false, 6, 380, 360)]
    [InlineData(false, 6, 391, 361)]
    // No limit, as companies that were already there: the whole break, minute for minute.
    [InlineData(true, 0, 361, 331)]
    [InlineData(false, 0, 20, 0)]
    public async Task TheBreak_NeverLeavesLessThanTheLimit(bool onceADay, int minHours, int elapsed, int worked)
    {
        Rule(Day(1, 1), 30, onceADay, minHours);
        _w.Worked(Ana, Utc(1, 4, 8), Utc(1, 4, 8).AddMinutes(elapsed), SiteA);

        Assert.Equal((worked, elapsed - worked), Assert.Single(await Shifts(4)));
    }

    [Fact]
    public async Task OnceADay_TheLimitIsOfTheWholeDay()
    {
        Rule(Day(1, 1), 30, true, 6);
        _w.Worked(Ana, Utc(1, 4, 7), Utc(1, 4, 11), SiteA);
        _w.Worked(Ana, Utc(1, 4, 12), Utc(1, 4, 14, 20), SiteA);

        Assert.Equal(new[] { (220, 20), (140, 0) }, await Shifts(4));
    }

    [Fact]
    public async Task TheLongestShift_LosesNoMoreThanItHas()
    {
        Rule(Day(1, 1), 120, true, 0.5m);
        Worked(4, 7, 1);
        Worked(4, 9, 1);

        Assert.Equal(new[] { (0, 60), (60, 0) }, await Shifts(4));
    }

    [Fact]
    public async Task ATypedBreak_IsNotCutToTheLimit()
    {
        Rule(Day(1, 1), 30, true, 6);
        _w.Punch(Ana, "clockin", Utc(1, 4, 8), SiteA);
        _w.Punch(Ana, "clockout", Utc(1, 4, 14, 10), SiteA, "{\"breakMinutes\":30}");

        Assert.Equal((340, 30), Assert.Single(await Shifts(4)));
    }

    [Fact]
    public async Task TheLongestShiftLosesIt_EvenWhenOnlyTheOtherSiteIsAskedFor()
    {
        Rule(Day(1, 1), 30, true, 6);
        Worked(4, 7, 3, SiteA);
        Worked(4, 11, 4, SiteB);

        Assert.Equal((180, 0), Assert.Single(await Shifts(4, SiteA)));
        Assert.Equal((210, 30), Assert.Single(await Shifts(4, SiteB)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABreakOnOneShift_MeansNoneIsTakenThatDay(bool clocked)
    {
        Rule(Day(1, 1), 30, true, 6);
        _w.Punch(Ana, "clockin", Utc(1, 4, 6), SiteA);
        if (clocked)
        {
            _w.Punch(Ana, "break_start", Utc(1, 4, 8), SiteA);
            _w.Punch(Ana, "break_end", Utc(1, 4, 8, 10), SiteA);
        }
        _w.Punch(Ana, "clockout", Utc(1, 4, 10), SiteA, clocked ? null : "{\"breakMinutes\":0}");
        Worked(4, 11, 7);

        Assert.Equal(new[] { clocked ? (230, 10) : (240, 0), (420, 0) }, await Shifts(4));
    }

    [Fact]
    public async Task PerShift_TheMinimumIsForEachShift()
    {
        Rule(Day(1, 1), 30, false, 6);
        Worked(4, 5, 7);
        Worked(4, 13, 4);

        Assert.Equal(new[] { (390, 30), (240, 0) }, await Shifts(4));
    }

    [Fact]
    public async Task TheOvertimeOutlook_CountsTheSame()
    {
        _w.NowIs(Utc(1, 8, 20));
        _w.Db.CompanySettings.Local.Single().WeeklyOvertimeThreshold = 37;
        Rule(Day(1, 1), 30, true, 6);
        foreach (var day in new[] { 4, 5, 6, 7, 8 }) { Worked(day, 7, 4); Worked(day, 12, 4); }
        await _w.Db.SaveChangesAsync();

        var person = Assert.Single((await _w.Outlook().GetAsync(CompanyId)).People);

        Assert.Equal(37.5, person.WorkedHours);
    }

    private BreakRuleService Rules() => new(_w.Db, new CompanyTimeZoneService(_w.Db), _w.Clock);

    private async Task<DateOnly?> Change(int? minutes = null, bool? onceADay = null, decimal? minHours = null, DateOnly? from = null)
    {
        var settings = _w.Db.CompanySettings.Single();
        var tooEarly = await Rules().ChangeAsync(settings, new BreakRuleChange(minutes, onceADay, minHours, from));
        if (tooEarly == null && minutes != null) settings.AutoDeductBreakMinutes = minutes.Value;
        await _w.Db.SaveChangesAsync();
        return tooEarly;
    }

    private List<(DateOnly, int, bool, decimal)> Versions() => _w.Db.BreakRuleVersions
        .OrderBy(v => v.EffectiveFrom).AsEnumerable().Select(v => (v.EffectiveFrom, v.Minutes, v.OnceADay, v.MinHours)).ToList();

    [Fact]
    public async Task AChange_StartsNextPayPeriod_AndKeepsTheOldRuleForEarlierDays()
    {
        Worked(29, 8, 8);
        await _w.Approve(Ana, Day(1, 29));

        Assert.Null(await Change(minutes: 60));

        Assert.Equal(new[] { (DateOnly.MinValue, 30, false, 0m), (Day(3, 1), 60, false, 0m) }, Versions());
        Assert.Equal((450, 30), Assert.Single(await Shifts(29)));
        var state = await Rules().GetAsync(_w.Db.CompanySettings.Single());
        Assert.Equal((60, (DateOnly?)Day(3, 1), Day(3, 1), 30), (state.Minutes, state.From, state.Suggested, state.Today.Minutes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItCannotReachADayAlreadyWorkedOrApproved(bool approved)
    {
        Worked(3, 8, 8, month: 2);
        await _w.Db.SaveChangesAsync();
        _w.NowIs(Utc(2, 5, 12));
        if (approved) await _w.Approve(Ana, Day(2, 3));

        Assert.Equal(Day(2, 4), await Change(minutes: 45, from: Day(2, 3)));
        Assert.Empty(Versions());
        Assert.Null(await Change(minutes: 45, from: Day(2, 4)));
        Assert.Equal((450, 30), Assert.Single(await Shifts(3, month: 2)));
    }

    [Fact]
    public async Task APunchStampedALittleAhead_StillProtectsItsDay()
    {
        _w.NowIs(Utc(2, 5, 12));
        _w.Punch(Ana, "clockin", Utc(2, 5, 12, 5), SiteA);
        await _w.Db.SaveChangesAsync();

        Assert.Equal(Day(2, 6), await Change(minutes: 45, from: Day(2, 5)));
    }

    [Fact]
    public async Task WithNothingWorked_ItCanStartWithTheCurrentPeriod_ButNotBefore()
    {
        Assert.Equal(Day(2, 1), await Change(minutes: 45, from: Day(1, 31)));
        Assert.Null(await Change(minutes: 45, from: Day(2, 1)));
    }

    [Fact]
    public async Task AVersionThatHasNotStarted_IsReplaced_AndGoingBackRemovesIt()
    {
        await Change(minutes: 60);
        await Change(minutes: 45, onceADay: true, minHours: 6);

        Assert.Equal(new[] { (DateOnly.MinValue, 30, false, 0m), (Day(3, 1), 45, true, 6m) }, Versions());

        await Change(minutes: 30, onceADay: false, minHours: 0);

        Assert.Equal(new[] { (DateOnly.MinValue, 30, false, 0m) }, Versions());
    }

    [Theory]
    // Where the company is, it is still 31 January; at the other site the February rule is already in force.
    [InlineData("Asia/Tokyo", 31, 18)]
    // The rule started today.
    [InlineData(null, 32, 18)]
    public async Task AVersionAlreadyInForceAnywhere_IsNeverReplaced(string? siteZone, int january, int hour)
    {
        if (siteZone != null) _w.Db.Locations.Local.Single(l => l.LocationId == SiteB).TimeZone = siteZone;
        Rule(DateOnly.MinValue, 30, false, 0);
        Rule(Day(2, 1), 60, false, 0);
        await _w.Db.SaveChangesAsync();
        _w.NowIs(new DateTime(2027, 1, 1, hour, 0, 0, DateTimeKind.Utc).AddDays(january - 1));

        Assert.Equal(Day(2, 2), await Change(minutes: 45, from: Day(2, 1)));
        Assert.Null(await Change(minutes: 30));

        Assert.Equal(new[] { (DateOnly.MinValue, 30, false, 0m), (Day(2, 1), 60, false, 0m) }, Versions().Take(2));
        Assert.All(Versions().Skip(2), v => Assert.True(v.Item1 > Day(2, 1)));
    }

    [Fact]
    public async Task SavingTheSameValues_AddsNothing()
    {
        await Change(minutes: 30, onceADay: false, minHours: 0);
        await Change();

        Assert.Empty(Versions());
    }

    [Fact]
    public async Task ANewCompany_StartsOnceADayOverSixHours()
    {
        var rule = BreakRuleVersion.ForNewCompany("new");

        Assert.Equal(("new", DateOnly.MinValue, 30, true, 6m), (rule.CompanyId, rule.EffectiveFrom, rule.Minutes, rule.OnceADay, rule.MinHours));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task TheCorrectionScreen_IsToldWhichBreaksTheRuleDecides()
    {
        Rule(Day(1, 1), 30, true, 6);
        Worked(4, 7, 3);
        Worked(4, 11, 4);
        await _w.Db.SaveChangesAsync();
        var people = new Moq.Mock<IPeopleService>().Object;

        var day = await new TimesheetDayService(_w.Db, _w.Service(), new CompanyTimeZoneService(_w.Db), people, _w.Planned(), _w.Clock)
            .GetAsync(CompanyId, Ana, Day(1, 4));

        Assert.Equal(new[] { (0, true), (30, true) }, day!.Shifts.Select(s => (s.BreakMinutes!.Value, s.BreakByRule)));
    }

    [Fact]
    public void TheMapper_KeepsAndSaysThePaidTypes()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();
        var stored = new CompanySettings { CompanyId = "1" };

        Assert.Equal(new[] { "Vacation", "PTO" }, mapper.Map<CompanySettingsDto>(stored).PaidTimeOffTypes!);
        mapper.Map(new CompanySettingsDto { CompanyId = "1", PaidTimeOffTypes = new() { "sick", "Unpaid", "Vacation", "nonsense" } }, stored);
        mapper.Map(new CompanySettingsDto { CompanyId = "1" }, stored);
        Assert.Equal(new[] { "Vacation", "Sick" }, mapper.Map<CompanySettingsDto>(stored).PaidTimeOffTypes!);
        mapper.Map(new CompanySettingsDto { CompanyId = "1", PaidTimeOffTypes = new() }, stored);
        Assert.Empty(mapper.Map<CompanySettingsDto>(stored).PaidTimeOffTypes!);
    }
}
