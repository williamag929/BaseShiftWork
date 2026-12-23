using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Schedules;

public class ShiftNoticesTests : IDisposable
{
    private const string CompanyId = WorkedTimeWorld.CompanyId;
    private static readonly DateTime Monday = new(2099, 1, 5, 7, 0, 0, DateTimeKind.Utc);

    private readonly WorkedTimeWorld _w = new();
    private readonly ShiftNotices _notices;
    private readonly ScheduleService _schedules;
    private readonly List<string> _sent = new();

    public ShiftNoticesTests()
    {
        _notices = new ShiftNotices(_w.Clock);
        _schedules = new ScheduleService(_w.Db, NullLogger<ScheduleService>.Instance, _notices);
        foreach (var (id, name) in new[] { (5, "Luis"), (6, "Bea") })
        {
            _w.Person(id, name);
            _w.Db.DeviceTokens.Add(new DeviceToken { CompanyId = CompanyId, PersonId = id, Token = $"ExpoPushToken[{name}]", Platform = "android" });
        }
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private CompanySettings Settings => _w.Db.CompanySettings.Single();

    private Task<Schedule> Plan(int day = 0, string status = "Published", int person = 5) => _schedules.Add(new Schedule
    {
        Name = "Shift", CompanyId = CompanyId, PersonId = person.ToString(), LocationId = WorkedTimeWorld.SiteA,
        StartDate = Monday.AddDays(day), EndDate = Monday.AddDays(day).AddHours(8), Status = status,
    });

    private Task Change(Schedule schedule, Action<Schedule> change)
    {
        var copy = (Schedule)_w.Db.Entry(schedule).CurrentValues.ToObject();
        change(copy);
        return _schedules.Update(copy);
    }

    private async Task<string[]> Told()
    {
        _sent.Clear();
        _w.Clock.Advance(ShiftNotices.Pause);
        foreach (var (company, changes) in _notices.Take())
            await FakePush.Create(_w.Db, _sent).NotifyShiftChangesAsync(company, changes);
        return _sent.SelectMany(b => JsonDocument.Parse(b).RootElement.EnumerateArray()
            .Select(m => $"{m.GetProperty("to").GetString()} {m.GetProperty("body").GetString()}".Replace('\u202f', ' '))).OrderBy(x => x).ToArray();
    }

    [Fact]
    public async Task PublishingAWeek_IsOneMessageForEachPerson()
    {
        for (var day = 0; day < 5; day++) await Plan(day);
        await Plan(person: 6);
        Assert.Equal(new[] { "ExpoPushToken[Bea] You have a new shift on Jan 5, 7:00 AM", "ExpoPushToken[Luis] New schedule available for Jan 5 - Jan 9" }, await Told());
    }

    [Fact]
    public async Task NothingIsSent_WhileTheManagerIsStillWorking()
    {
        await Plan();
        _w.Clock.Advance(TimeSpan.FromSeconds(30));
        await Plan(1);
        _w.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Empty(_notices.Take());
        _w.Clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(2, Assert.Single(_notices.Take()).Changes.Count);
        Assert.Empty(_notices.Take(everything: true));
    }

    [Fact]
    public async Task Drafts_TellNobody_UntilTheyArePublished()
    {
        var draft = await Plan(status: "unpublished");
        Assert.Empty(await Told());
        await Change(draft, s => s.Status = "published");
        Assert.Equal("ExpoPushToken[Luis] You have a new shift on Jan 5, 7:00 AM", Assert.Single(await Told()));
    }

    [Fact]
    public async Task ANewTime_IsTold_AndLockingIsNot()
    {
        var shift = await Plan();
        await Told();
        await Change(shift, s => s.Status = "locked");
        Assert.Empty(await Told());
        await Change(shift, s => s.StartDate = Monday.AddHours(2));
        Assert.Equal("ExpoPushToken[Luis] Your shift changed. It is now on Jan 5, 9:00 AM", Assert.Single(await Told()));
    }

    [Fact]
    public async Task AChangeThatIsUndone_TellsNobody()
    {
        var shift = await Plan();
        await Told();
        await Change(shift, s => s.StartDate = Monday.AddHours(2));
        await Change(shift, s => s.StartDate = Monday);
        Assert.Empty(await Told());
    }

    [Fact]
    public async Task GivingTheShiftToSomeoneElse_TellsBoth()
    {
        var shift = await Plan();
        await Told();
        await Change(shift, s => s.PersonId = "6");
        Assert.Equal(new[] { "ExpoPushToken[Bea] You have a new shift on Jan 5, 7:00 AM", "ExpoPushToken[Luis] You no longer have the shift on Jan 5, 7:00 AM" }, await Told());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARemovedShift_IsTold(bool voided)
    {
        var shift = await Plan();
        await Told();
        if (voided) await _schedules.VoidSchedule(CompanyId, shift.ScheduleId, "x"); else await _schedules.Delete(CompanyId, shift.ScheduleId);
        Assert.Equal("ExpoPushToken[Luis] You no longer have the shift on Jan 5, 7:00 AM", Assert.Single(await Told()));
    }

    [Fact]
    public async Task AnotherCompany_CannotRemoveTheShift()
    {
        var shift = await Plan();
        await Told();
        Assert.False(await _schedules.Delete("88", shift.ScheduleId));
        Assert.Null(await _schedules.VoidSchedule("88", shift.ScheduleId, "x"));
        Assert.Equal("Published", _w.Db.Schedules.Single().Status);
        Assert.Empty(await Told());
    }

    [Fact]
    public async Task CorrectingAShiftThatIsOver_TellsNobody()
    {
        var shift = await Plan();
        await Change(shift, s => { s.StartDate = new DateTime(2024, 1, 5, 7, 0, 0, DateTimeKind.Utc); s.EndDate = s.StartDate.AddHours(8); });
        Assert.Empty(await Told());
    }

    [Fact]
    public async Task APersonToldDirectly_IsNotToldAgain()
    {
        var shift = await Plan();
        _notices.Drop(CompanyId, $"schedule:{shift.ScheduleId}");
        Assert.Empty(await Told());
    }

    [Fact]
    public async Task EachSwitch_TurnsOffItsOwnMessages()
    {
        Settings.NotifyOnShiftAssignment = false;
        var shift = await Plan();
        Assert.Empty(await Told());
        await Change(shift, s => s.StartDate = Monday.AddHours(1));
        Assert.Single(await Told());
        Settings.NotifyOnShiftChanges = false;
        await _schedules.Delete(CompanyId, shift.ScheduleId);
        Assert.Empty(await Told());
    }

    [Fact]
    public async Task WithPushOff_NothingGoesToAnyPhone()
    {
        Settings.PushNotificationsEnabled = false;
        await Plan();
        Assert.Empty(await Told());
        var push = FakePush.Create(_w.Db, _sent);
        await push.NotifyTimeOffDecidedAsync(CompanyId, 5, Monday, Monday, true);
        Assert.False(await push.SendLocalizedNotificationToCompanyAsync(CompanyId, "bulletin_posted"));
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData(true, "Your time off from Jan 5 to Jan 6 was approved")]
    [InlineData(false, "Your time off from Jan 5 to Jan 6 was not approved")]
    public async Task TheTimeOffDecision_IsTold_UnlessTurnedOff(bool approved, string body)
    {
        var push = FakePush.Create(_w.Db, _sent);
        await push.NotifyTimeOffDecidedAsync(CompanyId, 5, Monday, Monday.AddDays(1), approved);
        Assert.Contains(body, Assert.Single(_sent));
        Settings.NotifyOnTimeOffApproval = false;
        await _w.Db.SaveChangesAsync();
        await push.NotifyTimeOffDecidedAsync(CompanyId, 5, Monday, Monday, approved);
        Assert.Single(_sent);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task WithoutThePhone_ItGoesByEmail_IfTheCompanyAllowsIt(bool allowed, int emails)
    {
        _w.Db.DeviceTokens.RemoveRange(_w.Db.DeviceTokens);
        Settings.EmailNotificationsEnabled = allowed;
        await _w.Db.SaveChangesAsync();
        var mail = new Moq.Mock<INotificationService>();
        await FakePush.Create(_w.Db, _sent, mail.Object).NotifyTimeOffDecidedAsync(CompanyId, 5, Monday, Monday, true);
        mail.Verify(m => m.SendEmailAsync("p5@x.com", "Time Off Approved", Moq.It.IsAny<string>()), Moq.Times.Exactly(emails));
    }
}
