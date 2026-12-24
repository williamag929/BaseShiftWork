using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using ShiftWork.Api.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Schedules;

// The week used here starts Sunday March 7, 2027.
public class ShiftPlanningTests : IDisposable
{
    private const int Ana = 501, Ben = 502, Cal = 503;
    private readonly WorkedTimeWorld _w = new();

    public ShiftPlanningTests()
    {
        _w.Person(Ana, "Ana");
        _w.Person(Ben, "Ben");
        _w.Person(Cal, "Cal");
        _w.Person(900, "Other company's", "99");
    }

    public void Dispose() => _w.Dispose();

    private ShiftCheckService Checks()
    {
        _w.Db.SaveChanges();
        var db = _w.NewContext();
        var settings = new CompanySettingsService(db);
        return new(db, settings, new PlannedShiftService(db, new CompanyTimeZoneService(db)));
    }

    private SeatRuleService Seats()
    {
        _w.Db.SaveChanges();
        var db = _w.NewContext();
        return new(db, new PlannedShiftService(db, new CompanyTimeZoneService(db)));
    }

    private static ShiftDraftDto Draft(int person, int day, int from = 7, int to = 15, int site = SiteA, int? id = null) =>
        new(id, person, site, Wall(3, day, from), Wall(3, day, to));

    private async Task<List<ShiftConflictDto>> ConflictsOf(params ShiftDraftDto[] drafts) =>
        (await Checks().CheckAsync(CompanyId, drafts)).Shifts.Last().Conflicts;

    private void TimeOff(int person, int day, string status = "Approved") => _w.Db.TimeOffRequests.Add(new TimeOffRequest
    {
        CompanyId = CompanyId, PersonId = person, Type = "Vacation", Status = status,
        StartDate = Wall(3, day, 0), EndDate = Wall(3, day, 0),
    });

    [Fact]
    public async Task AFreeShiftHasNothingInTheWay()
    {
        var result = await Checks().CheckAsync(CompanyId, new[] { Draft(Ana, 8) });

        Assert.True(result.TellsNew);
        Assert.True(result.TellsChanges);
        Assert.Empty(Assert.Single(result.Shifts).Conflicts);
    }

    [Fact]
    public async Task OverlapWithASavedShiftBlocks()
    {
        _w.Schedule(Ana, Wall(3, 8, 14), Wall(3, 8, 18), SiteB);

        var conflict = Assert.Single(await ConflictsOf(Draft(Ana, 8)));

        Assert.Equal(("overlap", true), (conflict.Code, conflict.Blocking));
    }

    [Fact]
    public async Task TwoNewShiftsOfOneCallOverlapEachOther()
    {
        Assert.Contains(await ConflictsOf(Draft(Ana, 8), Draft(Ana, 8, 12, 20, SiteB)), c => c.Code == "overlap");
    }

    [Fact]
    public async Task ApprovedTimeOffIsShownAndPendingIsNot()
    {
        TimeOff(Ana, 8);
        TimeOff(Ben, 8, "Pending");

        var conflict = Assert.Single(await ConflictsOf(Draft(Ana, 8)));

        Assert.Equal(("away", false), (conflict.Code, conflict.Blocking));
        Assert.Empty(await ConflictsOf(Draft(Ben, 8)));
    }

    [Fact]
    public async Task ACredentialThatRunsOutBeforeTheShiftIsShown()
    {
        _w.Db.Credentials.Add(new Credential { CompanyId = CompanyId, PersonId = Ana, Name = "OSHA 30", ExpiryDate = Wall(3, 7, 0) });

        var conflict = Assert.Single(await ConflictsOf(Draft(Ana, 8)));

        Assert.Equal(("credential", "OSHA 30"), (conflict.Code, conflict.Name));
        Assert.Empty(await ConflictsOf(Draft(Ana, 6)));
    }

    [Fact]
    public async Task HoursOverTheWeeklyOvertimeCountSavedAndNewShifts()
    {
        foreach (var day in new[] { 8, 9, 10, 11 }) _w.Schedule(Ana, Wall(3, day, 7), Wall(3, day, 16), SiteA);

        var conflict = Assert.Single(await ConflictsOf(Draft(Ana, 12, 7, 15)));

        Assert.Equal(("overtime", 44m, 40m), (conflict.Code, conflict.Hours, conflict.Limit));
    }

    [Fact]
    public async Task ASavedShiftBeingChangedDoesNotCountTwice()
    {
        var saved = _w.Schedule(Ana, Wall(3, 8, 7), Wall(3, 8, 15), SiteA);
        _w.Db.SaveChanges();

        Assert.Empty(await ConflictsOf(Draft(Ana, 8, 8, 16, id: saved.ScheduleId)));
    }

    [Fact]
    public async Task CandidatesLeaveOutWhoIsBusyOrAwayAndPreferWhoKnowsTheSite()
    {
        _w.Schedule(Cal, Wall(3, 1, 7), Wall(3, 1, 15), SiteA);
        _w.Person(504, "Dee");
        _w.Schedule(504, Wall(3, 8, 9), Wall(3, 8, 17), SiteB);
        _w.Person(505, "Eve");
        TimeOff(505, 8);

        var found = await Checks().CandidatesAsync(CompanyId, Draft(Ana, 8));

        Assert.Equal(new[] { Cal, Ben }, found.Select(c => c.PersonId));
        Assert.True(found[0].WorkedHere);
    }

    [Fact]
    public async Task SeatsAreFlexibleUntilTheSiteSaysOtherwise()
    {
        Assert.DoesNotContain(await Seats().GetAsync(CompanyId), r => r.FixedSeats);

        await Seats().SetAsync(CompanyId, SiteA, true);

        Assert.Equal(new[] { SiteA }, (await Seats().GetAsync(CompanyId)).Where(r => r.FixedSeats).Select(r => r.LocationId));
        Assert.Null(await Seats().SetAsync("99", SiteA, true));
    }

    [Fact]
    public async Task EditingASiteKeepsItsSeatRule()
    {
        await Seats().SetAsync(CompanyId, SiteA, true);
        var db = _w.NewContext();
        var site = db.Locations.AsNoTracking().Single(l => l.LocationId == SiteA);
        site.Settings = null;

        await new LocationService(db, NullLogger<LocationService>.Instance).Update(site);

        Assert.Contains(await Seats().GetAsync(CompanyId), r => r.LocationId == SiteA && r.FixedSeats);
    }

    private (SchedulesController Controller, ShiftNotices Notices) Api()
    {
        _w.Db.SaveChanges();
        var db = _w.NewContext();
        var settings = new CompanySettingsService(db);
        var notices = new ShiftNotices(_w.Clock);
        var planned = new PlannedShiftService(db, new CompanyTimeZoneService(db));
        var controller = new SchedulesController(
            new ScheduleService(db, NullLogger<ScheduleService>.Instance, notices),
            new LocationService(db, NullLogger<LocationService>.Instance), settings,
            new ScheduleValidationService(db, settings),
            new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper(),
            new MemoryCache(new MemoryCacheOptions()), NullLogger<SchedulesController>.Instance,
            notices, new SeatRuleService(db, planned), new CompanyBoundsService(db),
            new ShiftLockService(db, settings, new CompanyTimeZoneService(db), _w.Clock));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("email", "boss@x.com"), new Claim("email_verified", "true") }, "test")) },
        };
        return (controller, notices);
    }

    private static ScheduleDto Body(Schedule s, int? person = null, string? status = null) => new()
    {
        ScheduleId = s.ScheduleId, Name = s.Name, CompanyId = CompanyId, PersonId = person ?? int.Parse(s.PersonId),
        LocationId = s.LocationId!.Value, AreaId = AreaA, StartDate = s.StartDate, EndDate = s.EndDate, Status = status ?? s.Status,
    };

    private Schedule Saved(int person = Ana, string status = "published", int day = 8)
    {
        var s = _w.Schedule(person, Wall(3, day, 7), Wall(3, day, 15), SiteA, AreaA, status);
        _w.Db.SaveChanges();
        return s;
    }

    private static int? Code(IActionResult result) => (result as IStatusCodeActionResult)?.StatusCode;

    [Fact]
    public async Task AWarningStopsASaveUntilItIsAccepted()
    {
        foreach (var day in new[] { 7, 8, 9, 10, 11, 12 }) _w.Schedule(Ana, Wall(3, day, 6), Wall(3, day, 16), SiteB);
        var shift = Saved(Ben, "unpublished", day: 13);

        Assert.Equal(400, Code(await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, Body(shift, Ana))));
        Assert.Equal(200, Code(await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, Body(shift, Ana), acceptWarnings: true)));
    }

    [Fact]
    public async Task ThePersonDecidesWhetherAChangeIsToldToTheirPeople()
    {
        var shift = Saved();

        var told = Api();
        await told.Controller.PutSchedule(CompanyId, shift.ScheduleId, Body(shift, Ben));
        Assert.Single(told.Notices.Take(everything: true));

        var quiet = Api();
        await quiet.Controller.PutSchedule(CompanyId, shift.ScheduleId, Body(shift, Cal), tell: false);
        Assert.Empty(quiet.Notices.Take(everything: true));

        var removed = Api();
        await removed.Controller.DeleteSchedule(CompanyId, shift.ScheduleId, tell: false);
        Assert.Empty(removed.Notices.Take(everything: true));
    }

    private async Task<Schedule> FixedSeatOfSomebodyAway(string status = "published")
    {
        await Seats().SetAsync(CompanyId, SiteA, true);
        var shift = Saved(status: status);
        TimeOff(Ana, 8);
        return shift;
    }

    private async Task<int?> Put(Schedule shift, ScheduleDto body) =>
        Code(await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, body, acceptWarnings: true));

    public static IEnumerable<object[]> WaysToEmptyASeat() => new[]
    {
        "another day", "another site", "other hours", "unpublish", "void by update", "nobody", "somebody else who is away", "somebody inactive",
    }.Select(way => new object[] { way });

    [Theory]
    [MemberData(nameof(WaysToEmptyASeat))]
    public async Task AFixedSeatIsNotEmptiedByAnUpdate(string way)
    {
        var shift = await FixedSeatOfSomebodyAway();
        _w.Person(504, "Dee");
        TimeOff(504, 8);
        _w.Person(505, "Eve");
        _w.Db.Persons.Local.Single(p => p.PersonId == 505).Status = "Inactive";
        var body = Body(shift);
        switch (way)
        {
            case "another day": body = Body(shift, Ben); body.StartDate = Wall(3, 9, 7); body.EndDate = Wall(3, 9, 15); break;
            case "another site": body = Body(shift, Ben); body.LocationId = SiteB; body.AreaId = AreaB; break;
            case "other hours": body = Body(shift, Ben); body.EndDate = Wall(3, 8, 12); break;
            case "unpublish": body = Body(shift, Ben, "unpublished"); break;
            case "void by update": body = Body(shift, Ben, "void"); break;
            case "nobody": body.PersonId = 0; break;
            case "somebody else who is away": body = Body(shift, 504); break;
            case "somebody inactive": body = Body(shift, 505); break;
        }

        Assert.Equal(409, await Put(shift, body));
    }

    [Fact]
    public async Task AFixedSeatOfSomebodyAwayIsOnlyGivenToSomebodyElse()
    {
        var shift = await FixedSeatOfSomebodyAway();

        Assert.Equal(409, Code(await Api().Controller.DeleteSchedule(CompanyId, shift.ScheduleId)));
        Assert.Equal(409, Code((IActionResult)(await Api().Controller.VoidSchedule(CompanyId, shift.ScheduleId)).Result!));
        Assert.Equal(200, await Put(shift, Body(shift, Ben)));
    }

    [Fact]
    public async Task AnInactivePersonsFixedSeatMustBeRefilledToo()
    {
        await Seats().SetAsync(CompanyId, SiteA, true);
        var shift = Saved();
        _w.Db.Persons.Single(p => p.PersonId == Ana).Status = "Inactive";

        Assert.Equal(409, Code(await Api().Controller.DeleteSchedule(CompanyId, shift.ScheduleId)));
    }

    [Fact]
    public async Task ADraftIsNotAFilledSeatButCannotBePublishedWithSomebodyAway()
    {
        var shift = await FixedSeatOfSomebodyAway("unpublished");

        Assert.Equal(409, await Put(shift, Body(shift, status: "published")));
        Assert.Equal(204, Code(await Api().Controller.DeleteSchedule(CompanyId, shift.ScheduleId)));
    }

    private static string? Reason(IActionResult result) =>
        (result as ObjectResult)?.Value is { } body ? body.GetType().GetProperty("code")?.GetValue(body) as string : null;

    private async Task<(int?, string?)> PutSays(Schedule shift, ScheduleDto body)
    {
        var result = await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, body, acceptWarnings: true);
        return (Code(result), Reason(result));
    }

    private async Task<(int?, string?)> DeleteSays(Schedule shift)
    {
        var result = await Api().Controller.DeleteSchedule(CompanyId, shift.ScheduleId);
        return (Code(result), Reason(result));
    }

    private async Task<(int?, string?)> VoidSays(Schedule shift)
    {
        var result = (IActionResult)(await Api().Controller.VoidSchedule(CompanyId, shift.ScheduleId)).Result!;
        return (Code(result), Reason(result));
    }

    private ScheduleDto With(Schedule shift, Action<ScheduleDto> change)
    {
        var body = Body(shift);
        change(body);
        return body;
    }

    private void Midway(int person = Ana, int site = SiteA)
    {
        _w.Clock.SetUtcNow(Utc(3, 8, 9));
        _w.Punch(person, "clockin", Utc(3, 8, 7), site);
    }

    [Fact]
    public async Task ADraftIsNeverLocked()
    {
        var moved = Saved(status: "unpublished");
        var removed = Saved(Ben, "unpublished");
        Midway();
        _w.Clock.SetUtcNow(Utc(3, 9, 12));

        Assert.Equal((200, null), await PutSays(moved, With(moved, b => b.EndDate = Wall(3, 8, 12))));
        Assert.Equal((204, null), await DeleteSays(removed));
    }

    [Fact]
    public async Task AnEndedShiftWithoutPunchesMayBeVoidedOrGivenToWhoWorkedIt()
    {
        var given = Saved();
        var voided = Saved(Cal);
        _w.Clock.SetUtcNow(Utc(3, 9, 12));

        Assert.Equal((409, "shift_ended"), await DeleteSays(given));
        Assert.Equal((409, "shift_ended"), await PutSays(given, With(given, b => b.EndDate = Wall(3, 8, 17))));
        Assert.Equal((409, "shift_ended"), await PutSays(given, Body(given, status: "unpublished")));
        Assert.Equal((200, null), await PutSays(given, Body(given, Ben)));
        Assert.Equal((200, null), await VoidSays(voided));
    }

    [Fact]
    public async Task AnEndedFixedSeatOfSomebodyAwayMayBeVoided()
    {
        var shift = await FixedSeatOfSomebodyAway();
        _w.Clock.SetUtcNow(Utc(3, 9, 12));

        Assert.Equal((200, null), await VoidSays(shift));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AShiftWithPunchesKeepsPersonSiteAndStartButItsEndMayChange(bool fixedSeatAndGoneHome)
    {
        var shift = fixedSeatAndGoneHome ? await FixedSeatOfSomebodyAway() : Saved();
        Midway();

        Assert.Equal((409, "shift_worked"), await PutSays(shift, Body(shift, Ben)));
        Assert.Equal((409, "shift_worked"), await PutSays(shift, With(shift, b => b.StartDate = Wall(3, 8, 8))));
        Assert.Equal((409, "shift_worked"), await PutSays(shift, With(shift, b => { b.LocationId = SiteB; b.AreaId = AreaB; })));
        Assert.Equal((409, "shift_worked"), await PutSays(shift, Body(shift, status: "void")));
        Assert.Equal((409, "shift_worked"), await VoidSays(shift));
        Assert.Equal((409, "shift_worked"), await DeleteSays(shift));
        Assert.Equal((200, null), await PutSays(shift, With(shift, b => b.EndDate = Wall(3, 8, 17))));
        Assert.Equal((200, null), await PutSays(shift, With(shift, b => b.EndDate = Wall(3, 8, 11))));
    }

    [Fact]
    public async Task APunchAtAnotherSiteDoesNotLock()
    {
        var shift = Saved();
        Midway(site: SiteB);

        Assert.Equal((204, null), await DeleteSays(shift));
    }

    [Fact]
    public async Task ALockedShiftSaysSoAndNotARule()
    {
        var shift = Saved();
        _w.Schedule(Ben, Wall(3, 8, 9), Wall(3, 8, 11), SiteB);
        Midway();

        Assert.Equal((409, "shift_worked"), await PutSays(shift, Body(shift, Ben)));
    }

    [Fact]
    public async Task ARuleTheSavedShiftAlreadyBreaksDoesNotStopANoteOrPublishing()
    {
        _w.Schedule(Ana, Wall(3, 8, 9), Wall(3, 8, 11), SiteB);
        var shift = Saved(status: "unpublished");

        Assert.Equal((200, null), await PutSays(shift, With(shift, b => b.Description = "Gloves")));
        Assert.Equal((200, null), await PutSays(shift, Body(shift, status: "published")));
        Assert.Equal((400, null), await PutSays(shift, With(shift, b => b.EndDate = Wall(3, 8, 16))));
    }

    [Fact]
    public async Task AShiftThatStartsWhenItEndsIsRefused()
    {
        var shift = Saved();
        var empty = With(shift, b => b.EndDate = b.StartDate);

        Assert.Equal((400, "empty_shift"), await PutSays(shift, empty));
        empty.ScheduleId = 0;
        empty.PersonId = Ben;
        var created = (IActionResult)(await Api().Controller.PostSchedule(CompanyId, empty)).Result!;
        Assert.Equal((400, "empty_shift"), (Code(created)!.Value, Reason(created)));
    }

    /// <summary>A first change that is told, then a quiet one, and what is left to send.</summary>
    private async Task<IReadOnlyList<ShiftChange>> QuietlyAfter(Schedule shift, ScheduleDto? told, Func<SchedulesController, Task> quietly)
    {
        var api = Api();
        if (told != null) await api.Controller.PutSchedule(CompanyId, shift.ScheduleId, told);
        await quietly(api.Controller);
        return api.Notices.Take(everything: true).SelectMany(n => n.Changes).ToList();
    }

    [Fact]
    public async Task AQuietChangeBringsThePendingNoticeUpToDate()
    {
        var shift = Saved();

        var left = await QuietlyAfter(shift, Body(shift, Ben), c => c.PutSchedule(CompanyId, shift.ScheduleId,
            With(shift, b => { b.PersonId = Ben; b.EndDate = Wall(3, 8, 16); }), tell: false));

        var change = Assert.Single(left);
        Assert.Equal((Ana, Ben, 16), (change.Before!.PersonId, change.After!.PersonId, change.After.End.Hour));
    }

    [Fact]
    public async Task AQuietUndoOrRemovalLeavesTheRightNotice()
    {
        var back = Saved();
        Assert.Empty(await QuietlyAfter(back, Body(back, Ben), c => c.PutSchedule(CompanyId, back.ScheduleId, Body(back, Ana), tell: false)));

        var gone = Saved(Cal);
        var removed = Assert.Single(await QuietlyAfter(gone, Body(gone, Ben), c => c.DeleteSchedule(CompanyId, gone.ScheduleId, tell: false)));
        Assert.Equal((Cal, (ShiftSnapshot?)null), (removed.Before!.PersonId, removed.After));
    }

    [Fact]
    public async Task AQuietChangeWithNothingPendingTellsNobody()
    {
        var shift = Saved();

        Assert.Empty(await QuietlyAfter(shift, null, c => c.PutSchedule(CompanyId, shift.ScheduleId, Body(shift, Ben), tell: false)));
    }

    [Fact]
    public async Task GivingAShiftAwayMovesItsPartsAndCancelsTheOpenRequests()
    {
        var shift = Saved();
        _w.Db.ScheduleShifts.Add(new ScheduleShift
        {
            ScheduleId = shift.ScheduleId, CompanyId = CompanyId, PersonId = Ana, LocationId = SiteA, AreaId = AreaA,
            StartDate = shift.StartDate, EndDate = shift.EndDate, Status = "published",
        });
        _w.Db.ReplacementRequests.Add(new ReplacementRequest { CompanyId = CompanyId, ShiftId = shift.ScheduleId });
        _w.Db.SaveChanges();

        await Put(shift, Body(shift, Ben));

        Assert.Equal(Ben, _w.NewContext().ScheduleShifts.AsNoTracking().Single().PersonId);
        Assert.Equal("Cancelled", _w.NewContext().ReplacementRequests.AsNoTracking().Single().Status);
    }

    [Fact]
    public async Task APublishedPartOfAShiftCountsAsWork()
    {
        _w.ScheduleShift(Ana, Wall(3, 8, 14), Wall(3, 8, 18), SiteB);
        _w.ScheduleShift(Ben, Wall(3, 8, 14), Wall(3, 8, 18), SiteB, status: "unpublished");

        Assert.Equal("overlap", Assert.Single(await ConflictsOf(Draft(Ana, 8))).Code);
        Assert.Empty(await ConflictsOf(Draft(Ben, 8)));
        Assert.DoesNotContain(await Checks().CandidatesAsync(CompanyId, Draft(Cal, 8)), c => c.PersonId == Ana);
    }

    [Fact]
    public async Task RestIsKeptBetweenTheShiftsOfOneCallAndBeforeASavedOne()
    {
        var call = await Checks().CheckAsync(CompanyId, new[] { Draft(Ana, 8, 14, 22), Draft(Ana, 9, 4, 12) });
        Assert.All(call.Shifts, s => Assert.Contains(s.Conflicts, c => c.Code == "rest" && c.Blocking));

        _w.Schedule(Ben, Wall(3, 9, 4), Wall(3, 9, 12), SiteA);
        Assert.Contains(await ConflictsOf(Draft(Ben, 8, 14, 22)), c => c.Code == "rest");
    }

    [Fact]
    public async Task TheDailyMaximumCountsTheShiftsOfOneCall()
    {
        var call = await Checks().CheckAsync(CompanyId, new[] { Draft(Ana, 8, 5, 12), Draft(Ana, 8, 12, 19, SiteB) });

        Assert.All(call.Shifts, s => Assert.Contains(s.Conflicts, c => c.Code == "daily_max"));
    }

    [Fact]
    public async Task ANightSavedByTheWebOnOneDateEndsTheNextDay()
    {
        _w.Schedule(Ana, Wall(3, 8, 22), Wall(3, 8, 6), SiteA);

        Assert.Contains(await ConflictsOf(Draft(Ana, 9, 5, 13)), c => c.Code == "overlap");
    }

    [Fact]
    public async Task ASaveHoldsTheRestBeforeTheNextShiftToo()
    {
        _w.Schedule(Ben, Wall(3, 9, 4), Wall(3, 9, 12), SiteA);
        var shift = Saved();
        var late = Body(shift, Ben);
        late.StartDate = Wall(3, 8, 14);
        late.EndDate = Wall(3, 8, 22);

        Assert.Equal(400, await Put(shift, late));
    }

    [Fact]
    public async Task SomebodyAlreadyWorkingThoseHoursIsNeverFirstEvenWhereShiftsMayOverlap()
    {
        _w.Db.CompanySettings.Single().AllowOverlappingShifts = true;
        _w.Person(504, "Aaron");
        _w.Schedule(504, Wall(3, 8, 9), Wall(3, 8, 11), SiteA);

        var found = await Checks().CandidatesAsync(CompanyId, Draft(Ana, 8));

        Assert.Equal(504, found.Last().PersonId);
        Assert.Contains(found.Last().Conflicts, c => c.Code == "overlap" && !c.Blocking);
    }

    [Fact]
    public async Task CandidatesStopAtTwenty()
    {
        for (var id = 600; id < 630; id++) _w.Person(id, $"Worker {id}");

        Assert.Equal(20, (await Checks().CandidatesAsync(CompanyId, Draft(Ana, 8))).Count);
    }

    [Theory]
    [InlineData("schedules.create", true)]
    [InlineData("schedules.update", true)]
    [InlineData("schedules.read", false)]
    public async Task WhoMayWriteShiftsMayCheckThem(string permission, bool may)
    {
        _w.Db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu", Uid = "uid-1", Email = "u@x.com", DisplayName = "U", CompanyId = CompanyId });
        _w.Db.Permissions.Add(new Permission { PermissionId = 1, Key = permission, Name = permission, Description = "" });
        _w.Db.RolePermissions.Add(new RolePermission { RoleId = 9, PermissionId = 1 });
        _w.Db.UserRoles.Add(new UserRole { CompanyUserId = "cu", RoleId = 9, CompanyId = CompanyId });
        _w.Db.SaveChanges();
        var http = new DefaultHttpContext();
        http.Request.RouteValues["companyId"] = CompanyId;
        var requirement = new PermissionRequirement("schedules.create", "schedules.update");
        var context = new AuthorizationHandlerContext(new[] { requirement }, new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("user_id", "uid-1") }, "test")), http);

        await new PermissionAuthorizationHandler(_w.NewContext(), new HttpContextAccessor { HttpContext = http }).HandleAsync(context);

        Assert.Equal(may, context.HasSucceeded);
    }

    [Fact]
    public async Task AFlexibleSeatMayBeRemoved()
    {
        var shift = Saved();
        TimeOff(Ana, 8);

        Assert.Equal(204, Code(await Api().Controller.DeleteSchedule(CompanyId, shift.ScheduleId)));
    }
}
