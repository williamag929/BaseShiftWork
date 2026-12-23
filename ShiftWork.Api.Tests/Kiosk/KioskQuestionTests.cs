using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

public class KioskQuestionTests
{
    /// <summary>The kind of id a company gets when it signs up.</summary>
    private const string NewCompany = "3f2a9c1e-7b64-4d0a-9a55-0c1d2e3f4a5b";

    private readonly ShiftWorkContext _db = new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);
    private readonly KioskService _sut;

    public KioskQuestionTests() => _sut = new(_db, Mock.Of<IShiftEventService>());

    private async Task<int> Ask(string companyId, string text)
    {
        var question = new KioskQuestion { CompanyId = companyId, QuestionText = text, QuestionType = "yes_no" };
        _db.KioskQuestions.Add(question);
        await _db.SaveChangesAsync();
        return question.KioskQuestionId;
    }

    private async Task<Guid> ClockOut(params KioskAnswerRequest[] answers)
    {
        if (!await _db.Persons.AnyAsync(p => p.PersonId == 7))
        {
            _db.Persons.Add(new Person { PersonId = 7, CompanyId = NewCompany, Name = "Ana", Email = "ana@x.com", Status = "Active" });
            await _db.SaveChangesAsync();
        }
        var response = await _sut.ClockFromKioskAsync(NewCompany, new KioskClockRequest
        { PersonId = 7, EventType = "ClockOut", EventLogId = Guid.NewGuid(), Answers = answers.ToList() });
        return response.EventLogId;
    }

    private Task<List<KioskAnswer>> Stored(Guid punch) =>
        _db.KioskAnswers.AsNoTracking().Where(a => a.ShiftEventId == punch).OrderBy(a => a.KioskQuestionId).ToListAsync();

    private static KioskAnswerRequest Said(int question, string text) => new() { KioskQuestionId = question, AnswerText = text };

    [Fact]
    public async Task ATabletPunch_KeepsOnlyAnswersToItsOwnCompanysQuestions()
    {
        var mine = await Ask(NewCompany, "Were you hurt?");
        var theirs = await Ask("another-company", "Theirs");

        var punch = await ClockOut(Said(mine, "No"), Said(theirs, "x"), Said(mine, "Yes"), Said(999_999, "Deleted meanwhile"));

        Assert.Equal(new (int, string, string?)[] { (mine, "No", "Were you hurt?"), (999_999, "Deleted meanwhile", null) },
            (await Stored(punch)).Select(a => (a.KioskQuestionId, a.AnswerText, a.QuestionText)));
    }

    [Fact]
    public async Task AnAnswerPostedAgain_AddsNothing()
    {
        var mine = await Ask(NewCompany, "Were you hurt?");
        var theirs = await Ask("another-company", "Theirs");
        var punch = await ClockOut();
        KioskAnswer Answer(int question, string text) => new() { ShiftEventId = punch, KioskQuestionId = question, AnswerText = text };

        await _sut.PostAnswersAsync(new List<KioskAnswer> { Answer(mine, "No"), Answer(theirs, "x"), Answer(mine, "No") });
        await _sut.PostAnswersAsync(new List<KioskAnswer> { Answer(mine, "Yes"), Answer(999_999, "   ") });

        var stored = Assert.Single(await Stored(punch));
        Assert.Equal(("No", "Were you hurt?"), (stored.AnswerText, stored.QuestionText));
    }

    [Fact]
    public async Task AVeryLongAnswer_IsCutNotRefused()
    {
        var punch = await ClockOut(Said(await Ask(NewCompany, "Notes?"), new string('a', 2000)));

        Assert.Equal(500, Assert.Single(await Stored(punch)).AnswerText.Length);
    }

    [Theory]
    [InlineData("rating", null)]
    [InlineData("multiple_choice", null)]
    [InlineData("multiple_choice", "Only one")]
    [InlineData("multiple_choice", "Same|Same| ")]
    public async Task AQuestionNobodyCouldAnswer_IsNotSaved(string type, string? options)
    {
        var list = options?.Split('|').ToList();
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateQuestionAsync(NewCompany,
            new CreateKioskQuestionDto { QuestionText = "Q", QuestionType = type, Options = list }));

        var id = await Ask(NewCompany, "Q");
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.UpdateQuestionAsync(NewCompany, id,
            new UpdateKioskQuestionDto { QuestionText = "Q", QuestionType = type, Options = list }));
    }

    [Fact]
    public void AnswersAreFoundByTheirPunch() =>
        Assert.Contains(_db.Model.FindEntityType(typeof(KioskAnswer))!.GetIndexes(), i => !i.IsUnique && i.Properties.Single().Name == nameof(KioskAnswer.ShiftEventId));

    [Fact]
    public async Task ANewCompany_HasItsOwnQuestions()
    {
        var created = await _sut.CreateQuestionAsync(NewCompany, new CreateKioskQuestionDto { QuestionText = "Were you hurt today?" });

        Assert.Equal(NewCompany, created.CompanyId);
        Assert.Equal(created.QuestionId, Assert.Single(await _sut.GetActiveQuestionsAsync(NewCompany)).QuestionId);
        Assert.Empty(await _sut.GetAllQuestionsAsync("another-company"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.DeleteQuestionAsync("another-company", created.QuestionId));
    }

    [Fact]
    public async Task AQuestionStoredWithANumber_KeepsItsCompanyWhenTheDatabaseIsUpgraded()
    {
        if (TestDatabase.Server == null) return;
        await using var db = TestDatabase.Empty();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261223150814_BlankKioskPasswordAudit");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "KioskQuestions" ("CompanyId", "QuestionText", "QuestionType", "IsRequired", "IsActive", "DisplayOrder")
            VALUES (42, 'Were you hurt today?', 'yes_no', TRUE, TRUE, 1)
            """);

        await migrator.MigrateAsync();

        var question = Assert.Single(await db.KioskQuestions.AsNoTracking().Where(q => q.CompanyId == "42").ToListAsync());
        Assert.Equal("Were you hurt today?", question.QuestionText);
    }
}
