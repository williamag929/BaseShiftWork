using Moq;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

public class TimesheetDayServiceTests : IDisposable
{
    private static readonly DateOnly Tuesday = Day(1, 5);
    private readonly WorkedTimeWorld _w = new();
    private readonly Mock<IPeopleService> _people = new();
    private readonly TimesheetDayService _sut;

    public TimesheetDayServiceTests()
    {
        _w.Person(5, "Luis");
        _w.Person(9, "Marta");
        _w.Person(6, "Otro", "88");
        _sut = new TimesheetDayService(_w.Db, _w.Service(), new CompanyTimeZoneService(_w.Db), _people.Object, _w.Planned(), _w.Clock);
    }

    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task TheDay_CarriesThePhotoOfEachPunch()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA).PhotoUrl = "https://photos/in.jpg";
        _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA);

        var photos = Assert.Single((await Read()).Shifts).Photos!;

        Assert.Equal(new[] { ("clockin", "https://photos/in.jpg"), ("clockout", (string?)null) }, photos.Select(p => (p.Punch, p.PhotoUrl)));
    }

    [Fact]
    public async Task ACorrectedTime_StillSaysWhenItsPhotoWasTaken()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7, 12), SiteA).PhotoUrl = "https://photos/in.jpg";
        _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA);
        var day = await Read();
        Assert.All(Assert.Single(day.Shifts).Photos!, p => Assert.Null(p.TakenAt));

        day = (await Save(day, Same(day.Shifts[0]) with { Start = "07:00" })).Day!;
        day = (await Save(day, Same(day.Shifts[0]) with { Start = "06:45" })).Day!;

        Assert.Equal(new[] { "07:12", null }, Assert.Single(day.Shifts).Photos!.Select(p => p.TakenAt));
    }

    [Fact]
    public void ADevice_CannotSayWhenItsPhotoWasTaken() =>
        Assert.Equal("{}", PunchMarks.Remove("{\"photoAt\":\"2027-01-05T12:00:00Z\"}"));

    [Theory]
    // Five hours showed no break. Lengthened to eight with a typed 0, the rule must not take 30.
    [InlineData(13, "16:00", 0, 480)]
    // Eight hours showed 30. Shortened to five with a typed 30, the rule must not drop it.
    [InlineData(16, "13:00", 30, 270)]
    public async Task ABreakTypedInACorrection_IsKept_EvenWhenItIsWhatWasShown(int clockedOut, string newEnd, int typed, int worked)
    {
        _w.Db.BreakRuleVersions.Add(new BreakRuleVersion { CompanyId = CompanyId, EffectiveFrom = Day(1, 1), Minutes = 30, OnceADay = true, MinHours = 6 });
        _w.Punch(5, "clockin", Utc(1, 5, 8), SiteA);
        _w.Punch(5, "clockout", Utc(1, 5, clockedOut), SiteA);
        var day = await Read();
        Assert.Equal(typed, Assert.Single(day.Shifts).BreakMinutes);

        var saved = (await Save(day, Same(day.Shifts[0]) with { End = newEnd, BreakTyped = true })).Day!;

        Assert.Equal((worked, (int?)typed, false), (saved.Shifts[0].WorkedMinutes, saved.Shifts[0].BreakMinutes, saved.Shifts[0].BreakByRule));
    }

    [Theory]
    [InlineData(13, "16:00", 450)]
    [InlineData(16, "13:00", 300)]
    public async Task AnOlderApp_WhichDoesNotSayWhatWasTyped_WorksAsBefore(int clockedOut, string newEnd, int worked)
    {
        _w.Db.BreakRuleVersions.Add(new BreakRuleVersion { CompanyId = CompanyId, EffectiveFrom = Day(1, 1), Minutes = 30, OnceADay = true, MinHours = 6 });
        _w.Punch(5, "clockin", Utc(1, 5, 8), SiteA);
        _w.Punch(5, "clockout", Utc(1, 5, clockedOut), SiteA);
        var day = await Read();

        var saved = (await Save(day, Same(day.Shifts[0]) with { End = newEnd })).Day!;

        Assert.Equal(worked, saved.Shifts[0].WorkedMinutes);
    }

    private async Task<TimesheetDayDto> Read(DateOnly? day = null)
    {
        await _w.Db.SaveChangesAsync();
        return (await _sut.GetAsync(CompanyId, 5, day ?? Tuesday))!;
    }

    private static CorrectedShiftDto Same(TimesheetShiftDto s) => new(s.ClockInId, s.ClockOutId, s.LocationId, s.Start, s.End, s.BreakMinutes);

    private Task<TimesheetDayResult> Save(TimesheetDayDto day, params CorrectedShiftDto[] shifts) => Save(day, false, shifts);

    private Task<TimesheetDayResult> Save(TimesheetDayDto day, bool confirmed, params CorrectedShiftDto[] shifts) =>
        _sut.CorrectAsync(CompanyId, 5, day.Day, new CorrectTimesheetDayRequest(day.Version, "Olvidó salir", shifts.ToList(), confirmed), new ActingPerson(9, null));

    [Theory]
    [InlineData("07:00", "23:30", "long")]
    [InlineData("22:00", "06:00", "overnight")]
    [InlineData("15:32", "15:30", "long")]
    public async Task HoursThatLookWrong_AreSavedOnlyWhenTheyAreConfirmed(string start, string end, string problem)
    {
        _w.Punch(5, "clockin", Utc(1, 5, int.Parse(start[..2]), int.Parse(start[3..])), SiteA);
        var day = await Read();

        Assert.Equal(problem, (await Save(day, Same(day.Shifts[0]) with { End = end })).Problem);
        Assert.Single(_w.Db.ShiftEvents);
        Assert.Empty(_w.Db.PunchCorrections);
        Assert.Null((await Save(day, true, Same(day.Shifts[0]) with { End = end })).Problem);
    }

    [Fact]
    public async Task ANightTheScheduleHad_NeedsNoConfirmation_ButMoreThanSixteenHoursStillDoes()
    {
        _w.ScheduleShift(5, Wall(1, 5, 22), Wall(1, 6, 6), SiteA);
        _w.Punch(5, "clockin", Utc(1, 5, 22), SiteA);
        var day = await Read();

        Assert.Equal("long", (await Save(day, Same(day.Shifts[0]) with { End = "15:00" })).Problem);
        Assert.Null((await Save(day, Same(day.Shifts[0]) with { End = "06:00" })).Problem);
    }

    [Fact]
    public async Task AnUnpublishedNight_DoesNotCountAsPlanned()
    {
        _w.ScheduleShift(5, Wall(1, 5, 22), Wall(1, 6, 6), SiteA, status: "unpublished");
        _w.Punch(5, "clockin", Utc(1, 5, 22), SiteA);
        var day = await Read();

        Assert.Equal("overnight", (await Save(day, Same(day.Shifts[0]) with { End = "06:00" })).Problem);
    }

    [Theory]
    [InlineData("published")]
    [InlineData("Locked")]
    public async Task ANightInTheSchedules_SavedWithBothTimesOnOneDate_NeedsNoConfirmation(string status)
    {
        // The web grid saves a night shift like this, in the Schedules table.
        _w.Schedule(5, Wall(1, 5, 22), Wall(1, 5, 6), SiteA, status: status);
        _w.Punch(5, "clockin", Utc(1, 5, 22), SiteA);
        var day = await Read();

        Assert.Null((await Save(day, Same(day.Shifts[0]) with { End = "06:00" })).Problem);
    }

    [Fact]
    public async Task ADraftNight_DoesNotCountAsPlanned()
    {
        _w.ScheduleShift(5, Wall(1, 5, 22), Wall(1, 6, 6), SiteA, status: "draft");
        _w.Punch(5, "clockin", Utc(1, 5, 22), SiteA);
        var day = await Read();

        Assert.Equal("overnight", (await Save(day, Same(day.Shifts[0]) with { End = "06:00" })).Problem);
    }

    [Fact]
    public async Task ARecordedNight_CanHaveItsBreakChanged_WithoutConfirmingTheTimes()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 22), SiteA);
        _w.Punch(5, "clockout", Utc(1, 6, 6), SiteA);
        var day = await Read();

        Assert.Null((await Save(day, Same(day.Shifts[0]) with { BreakMinutes = 0 })).Problem);
    }

    [Fact]
    public async Task TheDay_ShowsTheAnswersGivenAtItsPunches()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        _w.Punch(5, "clockout", Utc(1, 5, 15, 30), SiteA);
        _w.Punch(9, "clockout", Utc(1, 5, 16), SiteA);
        await _w.Db.SaveChangesAsync();
        Guid PunchOf(int person, string type) => _w.Db.ShiftEvents.Single(e => e.PersonId == person && e.EventType == type).EventLogId;
        _w.Db.KioskQuestions.AddRange(
            new KioskQuestion { KioskQuestionId = 1, CompanyId = CompanyId, QuestionText = "Were you hurt today?", DisplayOrder = 2 },
            new KioskQuestion { KioskQuestionId = 2, CompanyId = CompanyId, QuestionText = "Did you take your break?", DisplayOrder = 1 },
            new KioskQuestion { KioskQuestionId = 3, CompanyId = "88", QuestionText = "Of another company" });
        var mine = PunchOf(5, "clockout");
        _w.Db.KioskAnswers.AddRange(
            new KioskAnswer { ShiftEventId = mine, KioskQuestionId = 1, AnswerText = "No" },
            new KioskAnswer { ShiftEventId = mine, KioskQuestionId = 2, AnswerText = "Yes" },
            new KioskAnswer { ShiftEventId = mine, KioskQuestionId = 3, AnswerText = "x" },
            new KioskAnswer { ShiftEventId = PunchOf(9, "clockout"), KioskQuestionId = 1, AnswerText = "Somebody else" });

        var day = await Read();

        // In the order the questions are asked. An answer to another company's question is not shown.
        Assert.Equal(new (string?, string?, string)[] { ("15:30", "Did you take your break?", "Yes"), ("15:30", "Were you hurt today?", "No") },
            day.Answers.Select(a => (a.At, a.Question, a.Answer)));
    }

    [Fact]
    public async Task AnAnswer_ShowsTheQuestionAsItWasAsked()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        _w.Punch(5, "clockout", Utc(1, 5, 15, 30), SiteA);
        await _w.Db.SaveChangesAsync();
        var punch = _w.Db.ShiftEvents.Single(e => e.EventType == "clockout").EventLogId;
        _w.Db.KioskQuestions.Add(new KioskQuestion { KioskQuestionId = 1, CompanyId = CompanyId, QuestionText = "New wording", QuestionType = "yes_no" });
        _w.Db.KioskAnswers.AddRange(
            new KioskAnswer { ShiftEventId = punch, KioskQuestionId = 1, AnswerText = "No", QuestionText = "Old wording" },
            new KioskAnswer { ShiftEventId = punch, KioskQuestionId = 2, AnswerText = "Yes", QuestionText = "Since deleted" },
            new KioskAnswer { ShiftEventId = punch, KioskQuestionId = 3, AnswerText = "older row" });

        var day = await Read();

        Assert.Equal(new (string?, string?)[] { ("Since deleted", null), (null, null), ("Old wording", "yes_no") },
            day.Answers.Select(a => (a.Question, a.Type)));
    }

    [Fact]
    public async Task AnswersOfANightShift_AreInTheOrderTheyWereGiven()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 22), SiteA);
        _w.Punch(5, "clockout", Utc(1, 6, 6), SiteA);
        await _w.Db.SaveChangesAsync();
        Guid Id(string type) => _w.Db.ShiftEvents.Single(e => e.EventType == type).EventLogId;
        _w.Db.KioskAnswers.AddRange(
            new KioskAnswer { ShiftEventId = Id("clockout"), KioskQuestionId = 1, AnswerText = "morning" },
            new KioskAnswer { ShiftEventId = Id("clockin"), KioskQuestionId = 1, AnswerText = "evening" });

        var day = await Read();

        Assert.Equal(new (string?, string)[] { ("22:00", "evening"), ("06:00", "morning") }, day.Answers.Select(a => (a.At, a.Answer)));
    }

    [Fact]
    public async Task APunchThatCameLateOrHadItsTimeMoved_SaysSo()
    {
        var clockIn = _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA, "{\"clockCorrectedSeconds\":-10800}");
        (clockIn.KioskDevice, clockIn.CreatedAt) = ("Pixel 8", Utc(1, 5, 12, 30));
        var clockOut = _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA);
        (clockOut.KioskDevice, clockOut.CreatedAt) = ("Pixel 8", Utc(1, 5, 15, 2));

        var note = Assert.Single(Assert.Single((await Read()).Shifts).Notes!);

        Assert.Equal(("clockin", -180, 5), (note.Punch, note.ClockCorrectedMinutes, note.ArrivedLateHours));
    }

    [Fact]
    public async Task AMarkThatIsNotSet_DoesNotHideHowThePunchArrived()
    {
        var clockIn = _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA, "{\"manualClockIn\":false,\"clockCorrectedSeconds\":-10800}");
        (clockIn.KioskDevice, clockIn.CreatedAt) = ("Pixel 8", Utc(1, 5, 7, 1));
        _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA);

        Assert.Equal(-180, Assert.Single(Assert.Single((await Read()).Shifts).Notes!).ClockCorrectedMinutes);
    }

    [Fact]
    public async Task AnAutomaticClockOut_BecomesTheRealTime_AndSaysWhoAndWhy()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7).AddSeconds(20), SiteA);
        _w.Punch(5, "clockout", Utc(1, 5, 19), SiteA, "{\"autoClockOut\":true,\"note\":\"x\"}");
        var day = await Read();
        Assert.Equal("auto-clock-out", Assert.Single(day.Shifts).Issue);

        var saved = (await Save(day, Same(day.Shifts[0]) with { End = "15:30" })).Day!;

        var shift = Assert.Single(saved.Shifts);
        Assert.Equal(("07:00", "15:30", 480, (string?)null), (shift.Start, shift.End, shift.WorkedMinutes, shift.Issue));
        var correction = Assert.Single(saved.Corrections);
        Assert.Equal(("Marta", "Olvidó salir"), (correction.By, correction.Reason));
        Assert.Equal("1633 Broadway 07:00–19:00 (30 min)", correction.Before);
        Assert.Equal("1633 Broadway 07:00–15:30 (30 min)", correction.After);
        // The clock-in was right: it keeps its seconds and is not marked as corrected.
        var clockIn = _w.Db.ShiftEvents.Single(e => e.EventType == "clockin");
        Assert.Equal((Utc(1, 5, 7).AddSeconds(20), (string?)null), (clockIn.EventDate, clockIn.EventObject));
        Assert.Contains("\"note\":\"x\"", _w.Db.ShiftEvents.Single(e => e.EventType == "clockout").EventObject);
    }

    [Fact]
    public async Task AMissingClockOut_IsAdded_AndThePersonIsNoLongerAtWork()
    {
        AtWork();
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        var day = await Read();

        var saved = (await Save(day, Same(day.Shifts[0]) with { End = "15:30" })).Day!;

        Assert.Equal((480, SiteA), (saved.Shifts[0].WorkedMinutes, saved.Shifts[0].LocationId));
        _people.Verify(p => p.UpdatePersonStatusShiftWork(5, "OffShift"), Times.Once);
    }

    [Fact]
    public async Task AnOldCorrection_DoesNotTouchWhereThePersonIsNow()
    {
        AtWork();
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        _w.Punch(5, "clockin", Utc(2, 1, 6), SiteA);
        var day = await Read();
        await Save(day, Same(day.Shifts[0]) with { End = "15:30", BreakMinutes = null });
        _people.VerifyNoOtherCalls();
    }

    private void AtWork() => _w.Db.Persons.Local.Single(p => p.PersonId == 5).StatusShiftWork = "OnShift:OnTime";

    [Fact]
    public async Task RemovingAnOpenShift_LetsThePersonClockInAgain()
    {
        AtWork();
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        var day = await Read();
        Assert.Empty((await Save(day)).Day!.Shifts);
        _people.Verify(p => p.UpdatePersonStatusShiftWork(5, "OffShift"), Times.Once);
    }

    [Fact]
    public async Task CorrectingTheStartPastMidnight_LeavesTheEndWhereItWas()
    {
        _w.Worked(5, Utc(1, 5, 23, 30), Utc(1, 6, 7), SiteA);
        var day = await Read();

        Assert.Empty((await Save(day, Same(day.Shifts[0]) with { Start = "00:15" })).Day!.Shifts);

        Assert.Equal(Utc(1, 6, 7), _w.Db.ShiftEvents.Single(e => e.EventType == "clockout").EventDate);
        var wednesday = await Read(Day(1, 6));
        Assert.Equal("00:15", Assert.Single(wednesday.Shifts).Start);
        Assert.Single(wednesday.Corrections);
    }

    [Fact]
    public async Task NoBreak_OnAShiftThatWasUnfinished_IsKept()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        var day = await Read();
        Assert.Null(day.Shifts[0].BreakMinutes);
        Assert.Equal(480, (await Save(day, Same(day.Shifts[0]) with { End = "15:00", BreakMinutes = 0 })).Day!.Shifts[0].WorkedMinutes);
    }

    [Fact]
    public async Task ABreakThatWasSet_CanGoBackToTheRule()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        var day = await Read();
        day = (await Save(day, Same(day.Shifts[0]) with { BreakMinutes = 0 })).Day!;
        var shift = (await Save(day, Same(day.Shifts[0]) with { BreakMinutes = null })).Day!.Shifts[0];
        Assert.Equal((450, true), (shift.WorkedMinutes, shift.BreakAutoDeducted));
    }

    [Fact]
    public async Task AClockedBreak_StaysTheSame_WhenTheShiftIsCutShort()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        _w.Punch(5, "break_start", Utc(1, 5, 11), SiteA);
        _w.Punch(5, "break_end", Utc(1, 5, 12), SiteA);
        var day = await Read();
        Assert.Equal(60, day.Shifts[0].BreakMinutes);
        Assert.Equal(210, (await Save(day, Same(day.Shifts[0]) with { End = "11:30" })).Day!.Shifts[0].WorkedMinutes);
    }

    [Fact]
    public async Task RemovingAShift_RemovesItsBreaks()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        _w.Punch(5, "startBreak", Utc(1, 5, 11), SiteA);
        _w.Punch(5, "endBreak", Utc(1, 5, 12), SiteA);
        var day = await Read();
        await Save(day);
        Assert.Empty(_w.Db.ShiftEvents);
        Assert.Contains("07:00–15:00", Assert.Single(_w.Db.PunchCorrections).Before);
    }

    [Fact]
    public async Task ANightShift_EndsTheNextDay()
    {
        var day = await Read();
        var saved = (await Save(day, true, new CorrectedShiftDto(null, null, SiteA, "22:00", "06:00", null))).Day!;
        Assert.Equal(450, Assert.Single(saved.Shifts).WorkedMinutes);
        Assert.Equal(Utc(1, 6, 6), _w.Db.ShiftEvents.Single(e => e.EventType == "clockout").EventDate);
    }

    [Fact]
    public async Task AClockOutWithoutClockIn_CanHaveStartedTheEveningBefore()
    {
        _w.Punch(5, "clockout", Utc(1, 5, 6), SiteA);
        var day = await Read();

        Assert.Empty((await Save(day, true, Same(day.Shifts[0]) with { Start = "22:00", BreakMinutes = null })).Day!.Shifts);

        var monday = await Read(Day(1, 4));
        Assert.Equal(450, Assert.Single(monday.Shifts).WorkedMinutes);
        Assert.Single(monday.Corrections);
    }

    [Fact]
    public async Task ABreakNotTaken_IsCountedAsWork()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        var day = await Read();
        Assert.True(day.Shifts[0].BreakAutoDeducted);

        var shift = (await Save(day, Same(day.Shifts[0]) with { BreakMinutes = 0 })).Day!.Shifts[0];

        Assert.Equal((480, 0, false), (shift.WorkedMinutes, shift.BreakMinutes, shift.BreakAutoDeducted));
    }

    [Fact]
    public async Task AShiftLeftOut_IsRemoved_AndTheOthersStay()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 11), SiteA);
        _w.Worked(5, Utc(1, 5, 12), Utc(1, 5, 16), SiteB);
        var day = await Read();

        var saved = (await Save(day, Same(day.Shifts[1]))).Day!;

        Assert.Equal(SiteB, Assert.Single(saved.Shifts).LocationId);
        Assert.Equal(2, _w.Db.ShiftEvents.Count());
    }

    [Fact]
    public async Task ADifferentSite_MovesTheHours()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        var day = await Read();
        Assert.Equal(SiteB, (await Save(day, Same(day.Shifts[0]) with { LocationId = SiteB })).Day!.Shifts[0].LocationId);
    }

    [Fact]
    public async Task TheSecondPassOfAnHour_IsKept_WhenOnlyTheEndChanges()
    {
        // Clocks go back on 7 November 2027: 01:30 happens twice.
        _w.Clock.SetUtcNow(new DateTimeOffset(2027, 11, 20, 0, 0, 0, TimeSpan.Zero));
        var first = new DateTime(2027, 11, 7, 5, 30, 0, DateTimeKind.Utc);
        _w.Worked(5, first, first.AddHours(8), SiteA);
        var day = await Read(Day(11, 7));
        await Save(day, Same(day.Shifts[0]) with { End = "09:00" });
        Assert.Equal(first, _w.Db.ShiftEvents.Single(e => e.EventType == "clockin").EventDate);
    }

    [Theory]
    [InlineData("times", null, "15:00", SiteA, null)]
    [InlineData("times", "7", "15:00", SiteA, null)]
    [InlineData("times", "15:00", "15:00", SiteA, null)]
    [InlineData("location", "07:00", "15:00", 999, null)]
    [InlineData("break", "07:00", "08:00", SiteA, 61)]
    [InlineData("break", "07:00", "08:00", SiteA, -1)]
    [InlineData("overlap", "05:30", "07:00", SiteA, null)] // the night shift of the day before ends at 06:00
    public async Task ABadShift_ChangesNothing(string problem, string? start, string? end, int site, int? pause)
    {
        _w.Worked(5, Utc(1, 4, 22), Utc(1, 5, 6), SiteA);
        var day = await Read();

        Assert.Equal(problem, (await Save(day, new CorrectedShiftDto(null, null, site, start, end, pause))).Problem);
        Assert.Equal(2, _w.Db.ShiftEvents.Count());
        Assert.Empty(_w.Db.PunchCorrections);
    }

    [Fact]
    public async Task HoursNotWorkedYet_AreRefused()
    {
        var today = await Read(Day(2, 1)); // it is 07:00 in New York
        Assert.Equal("future", (await Save(today, new CorrectedShiftDto(null, null, SiteA, "06:00", "08:00", null))).Problem);
    }

    [Fact]
    public async Task ARecordedTime_CannotBeBlanked()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        var day = await Read();
        Assert.Equal("times", (await Save(day, Same(day.Shifts[0]) with { End = null })).Problem);
    }

    [Fact]
    public async Task TwoPeopleCorrecting_TheSecondIsTold()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        var day = await Read();
        Assert.Null((await Save(day, Same(day.Shifts[0]) with { End = "14:00" })).Problem);
        Assert.Equal("changed", (await Save(day, Same(day.Shifts[0]) with { End = "16:00" })).Problem);
    }

    [Fact]
    public async Task WithoutAReason_OrWithoutAChange_NothingIsSaved()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        var day = await Read();
        Assert.Equal("nothing", (await Save(day, Same(day.Shifts[0]))).Problem);
        var blank = new CorrectTimesheetDayRequest(day.Version, "  ", new() { Same(day.Shifts[0]) with { End = "14:00" } });
        Assert.Equal("reason", (await _sut.CorrectAsync(CompanyId, 5, Tuesday, blank, new ActingPerson(9, null))).Problem);
        Assert.Empty(_w.Db.PunchCorrections);
    }

    [Fact]
    public async Task APersonOfAnotherCompany_IsNotFound()
    {
        await _w.Db.SaveChangesAsync();
        Assert.Null(await _sut.GetAsync(CompanyId, 6, Tuesday));
        Assert.Equal("not_found", (await _sut.CorrectAsync(CompanyId, 6, Tuesday, new CorrectTimesheetDayRequest("", "motivo", new()), new ActingPerson(9, null))).Problem);
    }

    [Fact]
    public async Task ACorrectedDay_IsMarkedInTimesheets_AndNeedsApprovalAgain()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        var day = await Read();
        await new ShiftSummaryApprovalService(_w.Db, _w.Service(), _w.Clock, new OwnHoursService(_w.Db, _w.Summaries())).SetAsync(CompanyId,
            new UpdateShiftSummaryApprovalRequest { PersonId = 5, Day = new DateTime(2027, 1, 5), Status = "approved" }, new ActingPerson(9, null));
        await Save(day, Same(day.Shifts[0]) with { BreakMinutes = 0 });

        var row = Assert.Single(await _w.Summaries().GetScheduleShiftSummary(CompanyId, new DateTime(2027, 1, 5), new DateTime(2027, 1, 5), null, null));

        Assert.True(row.Corrected);
        Assert.True(row.ChangedAfterApproval);
    }
}
