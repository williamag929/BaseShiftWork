using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

public class KioskQuestionTests
{
    /// <summary>The kind of id a company gets when it signs up.</summary>
    private const string NewCompany = "3f2a9c1e-7b64-4d0a-9a55-0c1d2e3f4a5b";

    private readonly KioskService _sut = new(
        new ShiftWorkContext(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options),
        Mock.Of<IShiftEventService>());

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
