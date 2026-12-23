using Microsoft.EntityFrameworkCore;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

/// <summary>A phone sends its answers again when the reply to the first send is lost.</summary>
public class KioskAnswerRepeatTests
{
    private readonly string _database = Guid.NewGuid().ToString();
    private readonly Guid _punch = Guid.NewGuid();

    public KioskAnswerRepeatTests()
    {
        using var db = Context();
        db.ShiftEvents.Add(new ShiftEvent { EventLogId = _punch, CompanyId = "1", PersonId = 7, EventType = "clockout", EventDate = DateTime.UtcNow });
        db.SaveChanges();
    }

    private ShiftWorkContext Context() =>
        new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database).Options);

    private async Task Send(params (int Question, string Text)[] answers)
    {
        await using var db = Context();
        await new KioskService(db, new Mock<IShiftEventService>().Object).PostAnswersAsync(
            answers.Select(a => new KioskAnswer { ShiftEventId = _punch, KioskQuestionId = a.Question, AnswerText = a.Text }).ToList());
    }

    private async Task<List<string>> Kept()
    {
        await using var db = Context();
        return await db.KioskAnswers.OrderBy(a => a.KioskQuestionId).Select(a => a.AnswerText).ToListAsync();
    }

    [Fact]
    public async Task TheSameAnswersSentAgain_AreKeptOnce()
    {
        await Send((1, "yes"), (2, "no"));
        await Send((1, "yes"), (2, "no"), (3, "late"));

        Assert.Equal(new[] { "yes", "no", "late" }, await Kept());
    }

    [Fact]
    public async Task TheSameAnswersArrivingTogether_AreKeptOnce()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Send((1, "yes"), (2, "no"))));

        Assert.Equal(new[] { "yes", "no" }, await Kept());
    }
}
