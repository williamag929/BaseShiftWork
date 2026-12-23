using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

public class AttendanceServiceTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    private readonly List<string> _sent = new();
    private readonly AttendanceService _sut;

    public AttendanceServiceTests()
    {
        _w.Person(5, "Luis");
        _w.Db.DeviceTokens.Add(new DeviceToken { CompanyId = CompanyId, PersonId = 5, Token = "ExpoPushToken[luis]", Platform = "android" });
        _sut = new AttendanceService(_w.Db, _w.Service(), _w.Planned(), new CompanySettingsService(_w.Db), new CompanyTimeZoneService(_w.Db),
            FakePush.Create(_w.Db, _sent), _w.Clock, NullLogger<AttendanceService>.Instance);
    }

    public void Dispose() => _w.Dispose();

    // Tuesday 5 January 2027, New York time. Planned 7:00 to 15:30 unless a test says otherwise.
    private void Planned(int startHour = 7, int endHour = 15, string status = "published", int person = 5) =>
        _w.Schedule(person, Wall(1, 5, startHour), Wall(1, 5, endHour, 30), SiteA, status: status);

    private async Task<int> RemindAt(int hour, int minute = 0)
    {
        await At(hour, minute);
        return await _sut.RemindAsync(CompanyId);
    }

    private async Task<AttendanceNowDto> NowAt(int hour, int minute = 0)
    {
        await At(hour, minute);
        return await _sut.GetNowAsync(CompanyId);
    }

    private async Task At(int hour, int minute)
    {
        await _w.Db.SaveChangesAsync();
        _w.Clock.AdjustTime(new DateTimeOffset(Utc(1, 5, hour, minute)));
    }

    private string Body(int index = 0) => JsonDocument.Parse(_sent[index]).RootElement[0].GetProperty("body").GetString()!;

    [Fact]
    public async Task WhoDidNotClockIn_IsToldOnce_TenMinutesAfterTheStart()
    {
        Planned();
        Assert.Equal(0, await RemindAt(7, 9));
        Assert.Equal(1, await RemindAt(7, 10));
        Assert.Equal(0, await RemindAt(7, 11));
        Assert.Equal("Your shift at 1633 Broadway started at 7:00 AM. If you are there, clock in now.", Body().Replace('\u202f', ' '));
        Assert.Single(_sent);
    }

    [Fact]
    public async Task TheReminder_IsInThePersonsLanguage()
    {
        _w.Db.Persons.Local.Single(p => p.PersonId == 5).PreferredLanguage = "es";
        Planned();
        await RemindAt(7, 10);
        Assert.StartsWith("Tu turno en 1633 Broadway ya empezó (7:00", Body());
    }

    [Fact]
    public async Task WhoClockedIn_EvenEarly_IsLeftAlone()
    {
        Planned();
        _w.Punch(5, "clockin", Utc(1, 5, 6, 40), SiteA);
        Assert.Equal(0, await RemindAt(7, 15));
        Assert.Empty((await NowAt(7, 15)).NotArrived);
    }

    [Fact]
    public async Task TheMorningShift_DoesNotCountForTheAfternoonOne()
    {
        Planned(7, 10);
        Planned(13, 16);
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 11), SiteA);
        Assert.Equal(1, await RemindAt(13, 10));
    }

    [Theory]
    [InlineData("unpublished")]
    [InlineData("void")]
    [InlineData("open")]
    public async Task OnlyPublishedShifts_Count(string status)
    {
        Planned(status: status);
        Assert.Equal(0, await RemindAt(7, 10));
    }

    [Fact]
    public async Task ApprovedTimeOff_IsRespected()
    {
        Planned();
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { CompanyId = CompanyId, PersonId = 5, Status = "Approved", StartDate = new DateTime(2027, 1, 5), EndDate = new DateTime(2027, 1, 5) });
        Assert.Equal(0, await RemindAt(7, 10));
        Assert.Empty((await NowAt(8)).NotArrived);
    }

    [Fact]
    public async Task ALockedShift_IsStillAShift()
    {
        Planned(status: "locked");
        Assert.Equal(1, await RemindAt(7, 10));
    }

    [Theory]
    [InlineData("{\"start\":\"2027-01-05T05:00:00.000Z\",\"end\":\"2027-01-05T05:00:00.000Z\"}", 0)]
    [InlineData("{\"start\":\"2027-01-03T00:00:00.000Z\",\"end\":\"2027-01-06T00:00:00.000Z\"}", 0)]
    [InlineData("{\"start\":\"2027-01-03T05:00:00.000Z\",\"end\":\"2027-01-04T05:00:00.000Z\"}", 1)]
    public async Task WhoIsReportedSick_IsNotAsked(string details, int reminders)
    {
        Planned();
        _w.Punch(5, "sick", Utc(1, 3, 6), eventObject: details);
        Assert.Equal(reminders, await RemindAt(7, 10));
        Assert.Equal(reminders, (await NowAt(8)).NotArrived.Count);
    }

    [Fact]
    public async Task TimeOffAskedFromAPhone_CoversItsOwnDay()
    {
        Planned();
        // 5 January at 8:30 PM in New York, saved as an instant.
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { CompanyId = CompanyId, PersonId = 5, Status = "Approved", StartDate = Utc(1, 5, 20, 30), EndDate = Utc(1, 5, 20, 30) });
        Assert.Equal(0, await RemindAt(7, 10));
    }

    [Fact]
    public async Task AnApprovedRequest_CountsOnlyItsHours_EvenWithTheEventItLeaves()
    {
        Planned();
        var request = new TimeOffRequest
        {
            CompanyId = CompanyId, PersonId = 5, Status = "Approved", StartDate = new DateTime(2027, 1, 5), EndDate = new DateTime(2027, 1, 5),
            IsPartialDay = true, PartialStartTime = new TimeSpan(13, 0, 0), PartialEndTime = new TimeSpan(15, 0, 0),
        };
        _w.Db.TimeOffRequests.Add(request);
        _w.Punch(5, "timeoff", Utc(1, 4, 9), eventObject: "{\"start\":\"2027-01-05T00:00:00\",\"end\":\"2027-01-05T00:00:00\",\"timeOffRequestId\":1}");
        Assert.Equal(1, await RemindAt(7, 10));
    }

    [Fact]
    public async Task WithTheFirstHoursOff_TheReminderWaitsUntilTheyEnd()
    {
        Planned();
        _w.Db.TimeOffRequests.Add(new TimeOffRequest
        {
            CompanyId = CompanyId, PersonId = 5, Status = "Approved", StartDate = new DateTime(2027, 1, 5), EndDate = new DateTime(2027, 1, 5),
            IsPartialDay = true, PartialStartTime = new TimeSpan(7, 0, 0), PartialEndTime = new TimeSpan(9, 0, 0),
        });
        Assert.Equal(0, await RemindAt(8));
        Assert.Equal(1, await RemindAt(9, 10));
    }

    [Fact]
    public async Task ANightShiftSavedOnOneDate_EndsTheNextDay()
    {
        _w.Schedule(5, Wall(1, 5, 1), Wall(1, 5, 0), SiteA);
        Assert.Equal(1, await RemindAt(1, 10));
    }

    [Fact]
    public async Task AWeekLongFrame_DoesNotHideAForgottenClockOut()
    {
        _w.Schedule(5, Wall(1, 4, 7), Wall(1, 8, 15), SiteA);
        _w.ScheduleShift(5, Wall(1, 5, 7), Wall(1, 5, 15, 30), SiteA);
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        Assert.Equal(1, await RemindAt(15, 40));
    }

    [Fact]
    public async Task APhoneTheServiceRefused_IsNotCountedAsTold()
    {
        _w.Db.DeviceTokens.Local.Single().Token = "ExpoPushToken[refused]";
        Planned();
        Assert.Equal(0, await RemindAt(7, 10));
        Assert.Null((await NowAt(7, 12)).NotArrived.Single().RemindedAt);
        Assert.Equal(0, await RemindAt(7, 13));
    }

    [Fact]
    public async Task TheList_SaysWhenRemindersAreOff()
    {
        Assert.True((await NowAt(8)).RemindersOn);
        _w.Db.CompanySettings.Local.Single().ClockReminderMinutes = 0;
        Assert.False((await NowAt(8)).RemindersOn);
    }

    [Fact]
    public async Task ApprovedHoursOff_OnlyCoverThoseHours()
    {
        Planned();
        _w.Db.TimeOffRequests.Add(new TimeOffRequest
        {
            CompanyId = CompanyId, PersonId = 5, Status = "Approved", StartDate = new DateTime(2027, 1, 5), EndDate = new DateTime(2027, 1, 5),
            IsPartialDay = true, PartialStartTime = new TimeSpan(13, 0, 0), PartialEndTime = new TimeSpan(15, 0, 0),
        });
        Assert.Equal(1, await RemindAt(7, 10));
    }

    [Fact]
    public async Task TheSameShiftInBothTables_IsOneReminder()
    {
        Planned();
        _w.ScheduleShift(5, Wall(1, 5, 7), Wall(1, 5, 15, 30), SiteA);
        Assert.Equal(1, await RemindAt(7, 10));
        Assert.Single((await NowAt(7, 10)).NotArrived);
    }

    [Fact]
    public async Task WhoForgotToClockOut_IsToldOnce()
    {
        Planned();
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        Assert.Equal(0, await RemindAt(15, 35));
        Assert.Equal(1, await RemindAt(15, 40));
        Assert.Equal(0, await RemindAt(15, 41));
        Assert.StartsWith("Your shift ended at 3:30", Body());
    }

    [Fact]
    public async Task ASecondShiftStillRunning_IsNotAForgottenClockOut()
    {
        Planned(7, 11);
        Planned(11, 18);
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        Assert.Equal(0, await RemindAt(12));
    }

    [Fact]
    public async Task WithoutAPlannedShift_TheReminderComesBeforeTheAutomaticClockOut()
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA);
        Assert.Equal(0, await RemindAt(17, 59));
        Assert.Equal(1, await RemindAt(18));
        Assert.StartsWith("You clocked in at 7:00", Body());
    }

    [Fact]
    public async Task OldShifts_AreNotRemindedAfterARestart_ButAreStillListed()
    {
        Planned();
        Assert.Equal(0, await RemindAt(8, 10));
        Assert.Single((await NowAt(8, 10)).NotArrived);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(10, false)]
    public async Task TheCompanyCanTurnItOff(int minutes, bool push)
    {
        Planned();
        var settings = _w.Db.CompanySettings.Local.Single();
        settings.ClockReminderMinutes = minutes;
        settings.PushNotificationsEnabled = push;
        Assert.Equal(0, await RemindAt(7, 10));
        Assert.Empty(_w.Db.ClockReminders);
    }

    [Fact]
    public async Task TheList_SaysWhoWasToldAndWhoCannotBe()
    {
        _w.Person(6, "Bea");
        _w.Person(7, "Otra", "88");
        _w.Db.Persons.Local.Single(p => p.PersonId == 6).PhoneNumber = "555-0101";
        Planned();
        Planned(person: 6);
        await RemindAt(7, 10);

        var list = (await NowAt(7, 12)).NotArrived;

        Assert.Equal(new[] { "Bea", "Luis" }, list.Select(p => p.Name).OrderBy(n => n));
        var luis = list.Single(p => p.PersonId == 5);
        Assert.Equal((true, (DateTime?)Utc(1, 5, 7, 10), "1633 Broadway", Utc(1, 5, 7)), (luis.HasPhone, luis.RemindedAt, luis.LocationName, luis.Since));
        var bea = list.Single(p => p.PersonId == 6);
        Assert.Equal((false, (DateTime?)null, "555-0101"), (bea.HasPhone, bea.RemindedAt, bea.PhoneNumber));
    }

    [Fact]
    public async Task ANightShift_IsReadInTheTimeOfItsSite()
    {
        _w.Schedule(5, Wall(1, 4, 22), Wall(1, 5, 6), SiteA);
        _w.Clock.AdjustTime(new DateTimeOffset(Utc(1, 4, 22, 10)));
        await _w.Db.SaveChangesAsync();
        Assert.Equal(1, await _sut.RemindAsync(CompanyId));
        Assert.Single((await NowAt(5)).NotArrived);
        Assert.Empty((await NowAt(6, 30)).NotArrived);
    }
}
