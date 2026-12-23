using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Http;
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
        return new(db, settings, new ScheduleValidationService(db, settings), new PlannedShiftService(db, new CompanyTimeZoneService(db)));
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

        Assert.True(result.TellsPeople);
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
            notices, new SeatRuleService(db, planned), new CompanyBoundsService(db));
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

    [Fact]
    public async Task AFixedSeatOfSomebodyWhoIsAwayIsRefilledNotRemovedOrPublished()
    {
        await Seats().SetAsync(CompanyId, SiteA, true);
        var shift = Saved(status: "unpublished");
        TimeOff(Ana, 8);

        Assert.Equal(409, Code(await Api().Controller.DeleteSchedule(CompanyId, shift.ScheduleId)));
        Assert.Equal(409, Code(await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, Body(shift, status: "published"), acceptWarnings: true)));
        Assert.Equal(200, Code(await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, Body(shift, Ben, "published"))));
    }

    [Fact]
    public void AShiftWithoutAnAreaPointsAtNone()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();

        Assert.Null(mapper.Map<Schedule>(new ScheduleDto { PersonId = Ana, AreaId = 0 }).AreaId);
    }

    [Fact]
    public async Task AShiftTakesOnlyTheCompanysPeopleAndSites()
    {
        _w.Site(77, "Elsewhere", "99");
        var shift = Saved();
        var another = Body(shift, 900);
        var elsewhere = Body(shift);
        elsewhere.LocationId = 77;

        Assert.Equal(400, Code(await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, another)));
        Assert.Equal(400, Code(await Api().Controller.PutSchedule(CompanyId, shift.ScheduleId, elsewhere)));
        another.ScheduleId = 0;
        another.StartDate = Wall(3, 20, 7);
        another.EndDate = Wall(3, 20, 15);
        Assert.Equal(400, Code((IActionResult)(await Api().Controller.PostSchedule(CompanyId, another)).Result!));
        Assert.Equal(Ana.ToString(), _w.NewContext().Schedules.AsNoTracking().Single().PersonId);
    }

    [Fact]
    public async Task WhoVoidsAShiftIsTheSignedInPerson()
    {
        var shift = Saved();

        await Api().Controller.VoidSchedule(CompanyId, shift.ScheduleId);

        Assert.Equal("boss@x.com", _w.NewContext().Schedules.AsNoTracking().Single().VoidedBy);
    }

    [Fact]
    public async Task AFlexibleSeatMayBeRemoved()
    {
        var shift = Saved();
        TimeOff(Ana, 8);

        Assert.Equal(204, Code(await Api().Controller.DeleteSchedule(CompanyId, shift.ScheduleId)));
    }
}
