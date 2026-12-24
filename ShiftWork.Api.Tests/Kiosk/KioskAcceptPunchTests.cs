using Microsoft.EntityFrameworkCore;
using Moq;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

/// <summary>The office accepts a held tablet punch: it becomes a punch like a correction does.</summary>
public class KioskAcceptPunchTests : IDisposable
{
    private const string Co = WorkedTimeWorld.CompanyId;
    private readonly WorkedTimeWorld _w = new();
    private readonly Mock<IPeopleService> _people = new();
    private static readonly ActingPerson Boss = new(9, null);

    public KioskAcceptPunchTests()
    {
        _w.Person(7, "Ana");
        _w.Person(9, "Marta");
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private TimesheetDayService Days(ShiftWork.Api.Data.ShiftWorkContext db) =>
        new(db, new WorkedTimeService(db, new CompanySettingsService(db), new CompanyTimeZoneService(db), _w.Clock),
            new CompanyTimeZoneService(db), _people.Object, new PlannedShiftService(db, new CompanyTimeZoneService(db)), _w.Clock);

    private KioskRefusedPunch Held(DateTime at, string type = "clockin")
    {
        var punch = new KioskRefusedPunch
        {
            CompanyId = Co, PersonId = 7, EventLogId = Guid.NewGuid(), EventType = type, EventDate = at,
            LocationId = WorkedTimeWorld.SiteA, Reason = "pin_changed", RecordedAt = at, PhotoUrl = "p.jpg",
        };
        _w.Db.KioskRefusedPunches.Add(punch);
        _w.Db.SaveChanges();
        return punch;
    }

    [ShiftWork.Api.Tests.TestHelpers.PostgresFact]
    public async Task TheHeldPunch_IsReadUnderThePersonsLock()
    {
        var held = Held(WorkedTimeWorld.Utc(1, 20, 8));
        var erasing = _w.NewContext();
        await using var locked = await DevicePunches.LockAsync(erasing, Co, 7);
        var accepting = Task.Run(() => Days(_w.NewContext()).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "ok", Boss));
        await Task.Delay(1500);
        await erasing.KioskRefusedPunches.Where(r => r.KioskRefusedPunchId == held.KioskRefusedPunchId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.PhotoUrl, (string?)null));
        await locked!.CommitAsync();

        Assert.Null(await accepting);
        Assert.Null((await _w.NewContext().ShiftEvents.SingleAsync()).PhotoUrl);
    }

    [Fact]
    public async Task Accepting_CreatesThePunch_AndSaysWhoAndWhen()
    {
        var held = Held(WorkedTimeWorld.Utc(1, 20, 8));

        Assert.Null(await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "Accepted tablet punch", Boss));

        var punch = await _w.NewContext().ShiftEvents.SingleAsync();
        Assert.Equal((held.EventLogId, 7, "clockin", held.EventDate, "p.jpg"),
            (punch.EventLogId, punch.PersonId, punch.EventType, punch.EventDate, punch.PhotoUrl));
        var kept = await _w.NewContext().KioskRefusedPunches.SingleAsync();
        Assert.Equal(("Marta", 9), (kept.AcceptedByName, kept.AcceptedByPersonId));
        Assert.Equal(_w.Clock.GetUtcNow().UtcDateTime, kept.AcceptedAt);
        Assert.NotNull(kept.ReviewedAt);
        Assert.Equal("Marta", (await _w.NewContext().PunchCorrections.SingleAsync()).CorrectedByName);
    }

    [Fact]
    public async Task ItCannotBeAcceptedTwice_NorByAnotherCompany()
    {
        var held = Held(WorkedTimeWorld.Utc(1, 20, 8));

        Assert.Equal("not_found", await Days(_w.Db).AcceptTabletPunchAsync("88", held.KioskRefusedPunchId, "r", Boss));
        Assert.Null(await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss));
        Assert.Equal("done", await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss));

        Assert.Equal(1, await _w.NewContext().ShiftEvents.CountAsync());
    }

    [Fact]
    public async Task AFutureTimeOrOneInsideRecordedHours_IsNotAccepted()
    {
        _w.Worked(7, WorkedTimeWorld.Utc(1, 20, 8), WorkedTimeWorld.Utc(1, 20, 16));
        _w.Db.SaveChanges();
        var inside = Held(WorkedTimeWorld.Utc(1, 20, 10));
        var ahead = Held(WorkedTimeWorld.Utc(3, 1, 8));

        Assert.Equal("overlap", await Days(_w.Db).AcceptTabletPunchAsync(Co, inside.KioskRefusedPunchId, "r", Boss));
        Assert.Equal("future", await Days(_w.Db).AcceptTabletPunchAsync(Co, ahead.KioskRefusedPunchId, "r", Boss));
    }

    [Theory]
    [InlineData("clockin", 20, 7, "clockout", 20, 23, 30, "long")]
    [InlineData("clockin", 20, 22, "clockout", 21, 6, 0, "overnight")]
    [InlineData("clockout", 21, 6, "clockin", 20, 22, 0, "overnight")]
    public async Task APunchThatWouldCompleteADoubtfulShift_IsNotAcceptedWithoutAYes(
        string recorded, int recordedDay, int recordedHour, string type, int day, int hour, int minute, string problem)
    {
        _w.Punch(7, recorded, WorkedTimeWorld.Utc(1, recordedDay, recordedHour), WorkedTimeWorld.SiteA);
        _w.Db.SaveChanges();
        var held = Held(WorkedTimeWorld.Utc(1, day, hour, minute), type);

        Assert.Equal(problem, await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss));

        Assert.Equal(1, await _w.NewContext().ShiftEvents.CountAsync());
        Assert.Null(await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss, confirmed: true));
    }

    [Fact]
    public async Task APunchThatCompletesAPlannedNight_IsAcceptedAtOnce()
    {
        _w.ScheduleShift(7, WorkedTimeWorld.Wall(1, 20, 22), WorkedTimeWorld.Wall(1, 21, 6), WorkedTimeWorld.SiteA);
        _w.Punch(7, "clockin", WorkedTimeWorld.Utc(1, 20, 22), WorkedTimeWorld.SiteA);
        _w.Db.SaveChanges();
        var held = Held(WorkedTimeWorld.Utc(1, 21, 6), "clockout");

        Assert.Null(await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss));
    }

    [Fact]
    public async Task TwoPeopleAcceptingAtOnce_CreateOnePunch()
    {
        if (TestDatabase.Server == null) return;
        var held = Held(WorkedTimeWorld.Utc(1, 20, 8));

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            using var db = _w.NewContext();
            return await Days(db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss);
        })));

        Assert.Equal(1, results.Count(r => r == null));
        Assert.Equal(1, await _w.NewContext().ShiftEvents.CountAsync());
    }

    [Theory]
    [InlineData("break_start")]
    [InlineData("break_end")]
    public async Task AHeldBreak_IsAcceptedInsideItsShift_AsABreak(string type)
    {
        _w.Worked(7, WorkedTimeWorld.Utc(1, 20, 8), WorkedTimeWorld.Utc(1, 20, 16));
        _w.Db.SaveChanges();
        var held = Held(WorkedTimeWorld.Utc(1, 20, 12), type);

        Assert.Null(await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss));

        var punch = await _w.NewContext().ShiftEvents.SingleAsync(e => e.EventLogId == held.EventLogId);
        Assert.Equal((type, (string?)null), (punch.EventType, punch.EventObject));
    }

    [Fact]
    public async Task AcceptingAPunch_KeepsOnlyTheCompanysAnswers_WithTheQuestionAsAsked()
    {
        var mine = new KioskQuestion { CompanyId = Co, QuestionText = "Were you hurt?", QuestionType = "yes_no" };
        var theirs = new KioskQuestion { CompanyId = "88", QuestionText = "Theirs", QuestionType = "yes_no" };
        _w.Db.KioskQuestions.AddRange(mine, theirs);
        _w.Db.SaveChanges();
        var held = Held(WorkedTimeWorld.Utc(1, 5, 15), "clockout");
        held.AnswersJson = $$"""
            [{"KioskQuestionId":{{mine.KioskQuestionId}},"AnswerText":"No","QuestionText":"As asked then"},
             {"KioskQuestionId":{{theirs.KioskQuestionId}},"AnswerText":"x"},
             {"KioskQuestionId":999999,"AnswerText":"Deleted meanwhile"}]
            """;
        _w.Db.SaveChanges();

        Assert.Null(await Days(_w.Db).AcceptTabletPunchAsync(Co, held.KioskRefusedPunchId, "r", Boss));

        Assert.Equal(new (string, string?)[] { ("No", "As asked then"), ("Deleted meanwhile", null) },
            _w.Db.KioskAnswers.Where(a => a.ShiftEventId == held.EventLogId).OrderBy(a => a.KioskQuestionId).Select(a => new { a.AnswerText, a.QuestionText })
                .AsEnumerable().Select(a => (a.AnswerText, a.QuestionText)));
    }
}
