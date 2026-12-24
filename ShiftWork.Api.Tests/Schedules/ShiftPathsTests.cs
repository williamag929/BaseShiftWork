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

// The same rules as the schedules routes, on the parts of a shift.
public class ShiftPathsTests : IDisposable
{
    private const int Ana = 501, Ben = 502, Stranger = 900, TheirSite = 77, TheirArea = 78;
    private readonly WorkedTimeWorld _w = new();
    private readonly Schedule _parent;
    private readonly ScheduleShift _part;

    public ShiftPathsTests()
    {
        _w.Person(Ana, "Ana");
        _w.Person(Ben, "Ben");
        _w.Person(Stranger, "Other company's", "99");
        _w.Site(TheirSite, "Theirs", "99");
        _w.Db.Areas.Add(new Area { AreaId = TheirArea, CompanyId = "99", LocationId = TheirSite, Name = "Theirs" });
        _parent = _w.Schedule(Ana, Wall(3, 8, 7), Wall(3, 8, 15), SiteA, AreaA);
        _w.Db.SaveChanges();
        _part = new ScheduleShift
        {
            ScheduleId = _parent.ScheduleId, CompanyId = CompanyId, PersonId = Ana, LocationId = SiteA, AreaId = AreaA,
            StartDate = Wall(3, 8, 7), EndDate = Wall(3, 8, 15), Status = "published", Notes = "", CreatedBy = "first@x.com",
        };
        _w.Db.ScheduleShifts.Add(_part);
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private static ControllerContext Boss() => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("email", "boss@x.com"), new Claim("email_verified", "true") }, "test")) },
    };

    private static readonly IMapper Mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();

    private ScheduleShiftsController Parts()
    {
        _w.Db.SaveChanges();
        var db = _w.NewContext();
        var settings = new CompanySettingsService(db);
        var zone = new CompanyTimeZoneService(db);
        return new(new ScheduleShiftService(db, NullLogger<ScheduleShiftService>.Instance, new ShiftNotices(_w.Clock), new PlannedShiftService(db, new CompanyTimeZoneService(db))), settings,
            new ScheduleValidationService(db, settings), Mapper, new MemoryCache(new MemoryCacheOptions()),
            NullLogger<ScheduleShiftsController>.Instance, new CompanyBoundsService(db),
            new SeatRuleService(db, new PlannedShiftService(db, zone)), new ShiftLockService(db, settings, zone, _w.Clock))
        { ControllerContext = Boss() };
    }

    private SchedulesController Shifts()
    {
        _w.Db.SaveChanges();
        var db = _w.NewContext();
        var settings = new CompanySettingsService(db);
        var zone = new CompanyTimeZoneService(db);
        var notices = new ShiftNotices(_w.Clock);
        return new(new ScheduleService(db, NullLogger<ScheduleService>.Instance, notices), new LocationService(db, NullLogger<LocationService>.Instance),
            settings, new ScheduleValidationService(db, settings), Mapper, new MemoryCache(new MemoryCacheOptions()),
            NullLogger<SchedulesController>.Instance, notices, new SeatRuleService(db, new PlannedShiftService(db, zone)),
            new CompanyBoundsService(db), new ShiftLockService(db, settings, zone, _w.Clock))
        { ControllerContext = Boss() };
    }

    private ScheduleShiftDto Body(Action<ScheduleShiftDto>? change = null)
    {
        var dto = Mapper.Map<ScheduleShiftDto>(_part);
        change?.Invoke(dto);
        return dto;
    }

    private static int? Code(IActionResult result) => (result as IStatusCodeActionResult)?.StatusCode;
    private async Task<int?> Put(ScheduleShiftDto body) => Code(await Parts().PutScheduleShift(CompanyId, _part.ScheduleShiftId, body));
    private async Task<int?> Delete() => Code(await Parts().DeleteScheduleShift(CompanyId, _part.ScheduleShiftId));
    private async Task<int?> Post(ScheduleShiftDto body) =>
        Code((IActionResult)(await Parts().PostScheduleShift(CompanyId, body)).Result!);

    private async Task FixedSeatOfAnaAway()
    {
        _w.Db.SaveChanges();
        var db = _w.NewContext();
        await new SeatRuleService(db, new PlannedShiftService(db, new CompanyTimeZoneService(db))).SetAsync(CompanyId, SiteA, true);
        _w.Db.TimeOffRequests.Add(new TimeOffRequest
        {
            CompanyId = CompanyId, PersonId = Ana, Type = "Vacation", Status = "Approved", StartDate = Wall(3, 8, 0), EndDate = Wall(3, 8, 0),
        });
    }

    [Fact]
    public async Task APartThatEndedWithoutPunchesMayOnlyBeGivenToWhoWorkedIt()
    {
        _w.Clock.SetUtcNow(Utc(3, 9, 12));

        Assert.Equal(409, await Put(Body(b => b.EndDate = Wall(3, 8, 17))));
        Assert.Equal(409, await Put(Body(b => b.Status = "unpublished")));
        Assert.Equal(409, await Delete());
        Assert.Equal(200, await Put(Body(b => b.Notes = "Bring gloves")));
        Assert.Equal(200, await Put(Body(b => b.PersonId = Ben)));
    }

    [Fact]
    public async Task APartWithPunchesKeepsPersonAndStartButItsEndMayChange()
    {
        _w.Clock.SetUtcNow(Utc(3, 8, 9));
        _w.Punch(Ana, "clockin", Utc(3, 8, 7), SiteA);

        Assert.Equal(409, await Put(Body(b => b.PersonId = Ben)));
        Assert.Equal(409, await Put(Body(b => b.Status = "unpublished")));
        Assert.Equal(409, await Delete());
        Assert.Equal(200, await Put(Body(b => b.EndDate = Wall(3, 8, 11))));
    }

    [Fact]
    public async Task ARuleTheSavedPartAlreadyBreaksDoesNotStopANote()
    {
        var settings = await new CompanySettingsService(_w.Db).GetOrCreateSettings(CompanyId);
        settings.MaximumDailyHours = 4;

        Assert.Equal(200, await Put(Body(b => b.Notes = "Bring gloves")));
        Assert.Equal(400, await Put(Body(b => b.EndDate = Wall(3, 8, 16))));
    }

    [Fact]
    public async Task APartThatStartsWhenItEndsIsRefused()
    {
        Assert.Equal(400, await Put(Body(b => b.EndDate = b.StartDate)));
        Assert.Equal(400, await Post(Body(b => { b.ScheduleShiftId = 0; b.StartDate = b.EndDate = Wall(3, 9, 7); })));
    }

    [Fact]
    public async Task APartOfAFixedSeatOfSomebodyAwayIsOnlyGivenToSomebodyElse()
    {
        await FixedSeatOfAnaAway();

        Assert.Equal(409, await Delete());
        Assert.Equal(409, await Put(Body(b => { b.PersonId = Ben; b.StartDate = Wall(3, 9, 7); b.EndDate = Wall(3, 9, 15); })));
        Assert.Equal(200, await Put(Body(b => b.PersonId = Ben)));
    }

    [Fact]
    public async Task APublishedPartIsNotCreatedInAFixedSeatForSomebodyAway()
    {
        await FixedSeatOfAnaAway();
        _w.Db.ScheduleShifts.Remove(_part);
        _w.Db.Schedules.Remove(_parent);
        var other = _w.Schedule(Ben, Wall(3, 10, 7), Wall(3, 10, 15), SiteA, AreaA);
        _w.Db.SaveChanges();

        Assert.Equal(409, await Post(Body(b => { b.ScheduleShiftId = 0; b.ScheduleId = other.ScheduleId; })));
    }

    [Theory]
    [InlineData("shift")]
    [InlineData("person")]
    [InlineData("site")]
    [InlineData("area")]
    public async Task APartTakesOnlyTheCompanysOwn(string what)
    {
        var theirs = _w.Schedule(Stranger, Wall(3, 20, 7), Wall(3, 20, 15), TheirSite, TheirArea);
        theirs.CompanyId = "99";
        _w.Db.SaveChanges();
        void Borrow(ScheduleShiftDto b)
        {
            if (what == "shift") b.ScheduleId = theirs.ScheduleId;
            if (what == "person") b.PersonId = Stranger;
            if (what == "site") b.LocationId = TheirSite;
            if (what == "area") b.AreaId = TheirArea;
        }

        Assert.Equal(400, await Put(Body(Borrow)));
        Assert.Equal(400, await Post(Body(b => { Borrow(b); b.ScheduleShiftId = 0; b.StartDate = Wall(3, 9, 7); b.EndDate = Wall(3, 9, 15); })));
    }

    [Fact]
    public async Task APartTakesOnlyAnAreaOfItsOwnSite()
    {
        Assert.Equal(400, await Put(Body(b => b.AreaId = AreaB)));
        Assert.Equal(400, await Post(Body(b => { b.ScheduleShiftId = 0; b.AreaId = AreaB; b.StartDate = Wall(3, 9, 7); b.EndDate = Wall(3, 9, 15); })));

        // What was saved that way before is not held up by it.
        _part.AreaId = AreaB;
        Assert.Equal(200, await Put(Body(b => b.Notes = "gate code")));
    }

    [Fact]
    public async Task WhoWroteAPartIsWhoIsSignedIn()
    {
        await Put(Body(b => { b.Notes = "x"; b.CreatedBy = "forged"; b.UpdatedBy = "forged"; }));
        await Post(Body(b => { b.ScheduleShiftId = 0; b.StartDate = Wall(3, 9, 7); b.EndDate = Wall(3, 9, 15); b.CreatedBy = "forged"; }));

        var parts = _w.NewContext().ScheduleShifts.AsNoTracking().OrderBy(p => p.ScheduleShiftId).ToList();
        Assert.Equal(("first@x.com", "boss@x.com"), (parts[0].CreatedBy, parts[0].UpdatedBy));
        Assert.Equal("boss@x.com", parts[1].CreatedBy);
    }

    [Fact]
    public async Task WhoWroteAShiftIsWhoIsSignedIn()
    {
        _parent.CreatedBy = "first@x.com";
        _w.Db.SaveChanges();
        ScheduleDto Shift(int id, int day) => new()
        {
            ScheduleId = id, Name = "Shift", CompanyId = CompanyId, PersonId = Ben, LocationId = SiteA, AreaId = AreaA,
            StartDate = Wall(3, day, 7), EndDate = Wall(3, day, 15), Status = "published", CreatedBy = "forged", UpdatedBy = "forged",
        };

        await Shifts().PutSchedule(CompanyId, _parent.ScheduleId, Shift(_parent.ScheduleId, 8));
        await Shifts().PostSchedule(CompanyId, Shift(0, 11));

        var shifts = _w.NewContext().Schedules.AsNoTracking().OrderBy(s => s.ScheduleId).ToList();
        Assert.Equal(("first@x.com", "boss@x.com"), (shifts[0].CreatedBy, shifts[0].UpdatedBy));
        Assert.Equal("boss@x.com", shifts[1].CreatedBy);
    }

    [Theory]
    [InlineData(TheirArea)]
    [InlineData(AreaB)]
    public async Task AShiftTakesOnlyAnAreaOfItsOwnSite(int area)
    {
        ScheduleDto Shift(int id, int day) => new()
        {
            ScheduleId = id, Name = "Shift", CompanyId = CompanyId, PersonId = Ana, LocationId = SiteA, AreaId = area,
            StartDate = Wall(3, day, 7), EndDate = Wall(3, day, 15), Status = "published",
        };

        Assert.Equal(400, Code(await Shifts().PutSchedule(CompanyId, _parent.ScheduleId, Shift(_parent.ScheduleId, 8))));
        Assert.Equal(400, Code((IActionResult)(await Shifts().PostSchedule(CompanyId, Shift(0, 11))).Result!));
    }

    [Fact]
    public async Task AnOlderShiftWithAStrayAreaCanStillBeNoted()
    {
        _parent.AreaId = AreaB;
        _w.Db.SaveChanges();
        var shift = Mapper.Map<ScheduleDto>(_parent);
        shift.Description = "Gloves";

        Assert.Equal(200, Code(await Shifts().PutSchedule(CompanyId, _parent.ScheduleId, shift)));
    }

    private ScheduleDto Stored(Action<ScheduleDto> change)
    {
        var dto = Mapper.Map<ScheduleDto>(_parent);
        change(dto);
        return dto;
    }

    private Schedule Saved(int id) => _w.NewContext().Schedules.AsNoTracking().Single(s => s.ScheduleId == id);

    [Fact]
    public async Task BringingBackAVoidedShiftRunsTheRules()
    {
        _parent.Status = "void";
        _w.Schedule(Ana, Wall(3, 8, 9), Wall(3, 8, 11), SiteB);

        Assert.Equal(400, Code(await Shifts().PutSchedule(CompanyId, _parent.ScheduleId, Stored(s => s.Status = "published"))));
        Assert.Equal("void", Saved(_parent.ScheduleId).Status);
    }

    [Fact]
    public async Task WhoVoidedAShiftIsSaidByTheServer()
    {
        void Forged(ScheduleDto s) { s.VoidedBy = "forged"; s.VoidedAt = Wall(1, 1, 0); }

        await Shifts().PutSchedule(CompanyId, _parent.ScheduleId, Stored(Forged));
        Assert.Null(Saved(_parent.ScheduleId).VoidedBy);
        Assert.Null(Saved(_parent.ScheduleId).VoidedAt);

        await Shifts().PutSchedule(CompanyId, _parent.ScheduleId, Stored(s => { Forged(s); s.Status = "void"; }));
        Assert.Equal("boss@x.com", Saved(_parent.ScheduleId).VoidedBy);
        Assert.NotEqual(Wall(1, 1, 0), Saved(_parent.ScheduleId).VoidedAt);
    }

    [Theory]
    [InlineData("published", false, 409)]
    [InlineData("unpublished", true, 409)]
    [InlineData("unpublished", false, 204)]
    public async Task ADraftShiftDoesNotTakePublishedOrWorkedPartsWithIt(string part, bool punched, int expected)
    {
        _parent.Status = "unpublished";
        _part.Status = part;
        if (punched)
        {
            _w.Clock.SetUtcNow(Utc(3, 8, 9));
            _w.Punch(Ana, "clockin", Utc(3, 8, 7), SiteA);
        }

        Assert.Equal(expected, Code(await Shifts().DeleteSchedule(CompanyId, _parent.ScheduleId)));
        // The test database does not cascade, so only what a refusal keeps is looked at.
        if (expected == 409) Assert.Single(_w.NewContext().ScheduleShifts.ToList());
    }

    [Theory]
    [InlineData("published", false)]
    [InlineData("unpublished", true)]
    public async Task APublishedShiftDoesNotTakeSomebodyElsesPublishedOrWorkedPartWithIt(string part, bool punched)
    {
        _part.PersonId = Ben;
        _part.Status = part;
        if (punched)
        {
            _w.Clock.SetUtcNow(Utc(3, 8, 9));
            _w.Punch(Ben, "clockin", Utc(3, 8, 7), SiteA);
        }

        Assert.Equal(409, Code(await Shifts().DeleteSchedule(CompanyId, _parent.ScheduleId)));
        Assert.Single(_w.NewContext().ScheduleShifts.ToList());
    }
}
