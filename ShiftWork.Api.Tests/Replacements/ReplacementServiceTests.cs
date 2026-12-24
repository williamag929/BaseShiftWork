using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Replacements;

public class ReplacementServiceTests : IDisposable
{
    private static readonly ActingPerson Manager = new(9, "cu-9");
    private readonly WorkedTimeWorld _w = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly Schedule _shift;

    public ReplacementServiceTests()
    {
        // The clock is February 1, 2027. DateDiffMinute does not run in memory, so the hour limits are off.
        var settings = _w.Db.CompanySettings.Single();
        settings.MaximumDailyHours = null;
        settings.MaximumWeeklyHours = null;
        _w.Person(5, "Ana");
        _w.Person(6, "Luis");
        _w.Person(50, "Other", companyId: "88");
        _shift = _w.Schedule(5, Wall(2, 10, 7), Wall(2, 10, 15), SiteA);
        _w.Db.SaveChanges();
        _w.Db.ReplacementRequests.Add(new ReplacementRequest { RequestId = 1, CompanyId = CompanyId, ShiftId = _shift.ScheduleId });
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private ReplacementService Sut(ShiftWorkContext? db = null, List<string>? sent = null)
    {
        db ??= _w.Db;
        return new ReplacementService(db, new ScheduleValidationService(db, new CompanySettingsService(db)), new CompanyTimeZoneService(db),
            FakePush.Create(db, sent), _cache, _w.Clock, NullLogger<ReplacementService>.Instance, new ShiftNotices(_w.Clock),
            new SeatRuleService(db, new PlannedShiftService(db, new CompanyTimeZoneService(db))),
            new ShiftLockService(db, new CompanySettingsService(db), new CompanyTimeZoneService(db), _w.Clock));
    }

    private async Task<ReplacementResult> Accept(int personId = 6, bool acceptWarnings = false)
    {
        await _w.Db.SaveChangesAsync();
        return await Sut().AcceptAsync(CompanyId, 1, personId, acceptWarnings, Manager);
    }

    private async Task AssertNothingChanged()
    {
        await using var db = _w.NewContext();
        Assert.Equal("5", db.Schedules.Single(s => s.ScheduleId == _shift.ScheduleId).PersonId);
        Assert.Equal("Open", db.ReplacementRequests.Single().Status);
    }

    [Theory]
    [InlineData("published", true)]
    [InlineData("unpublished", false)]
    public async Task Accept_TellsPeopleOnlyAboutAShiftTheyCanSee(string status, bool told)
    {
        _shift.Status = status;
        foreach (var id in new[] { 5, 6 })
        {
            _w.Db.DeviceTokens.Add(new DeviceToken { CompanyId = CompanyId, PersonId = id, Token = $"ExpoPushToken[{id}]", Platform = "android" });
        }
        await _w.Db.SaveChangesAsync();
        var sent = new List<string>();

        Assert.Equal(200, (await Sut(sent: sent).AcceptAsync(CompanyId, 1, 6, false, Manager)).StatusCode);

        Assert.Equal(told, sent.Count > 0);
    }

    private void AnaHasStarted()
    {
        _w.Clock.SetUtcNow(Utc(2, 10, 11, 3));
        _w.Punch(5, "clockin", Utc(2, 10, 7), SiteA);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Accept_OfAStartedShift_GivesTheCandidateTheRest(bool clockedOut)
    {
        AnaHasStarted();
        if (clockedOut) _w.Punch(5, "clockout", Utc(2, 10, 10, 40), SiteA);

        Assert.Equal(200, (await Accept()).StatusCode);

        await using var db = _w.NewContext();
        var shifts = db.Schedules.OrderBy(s => s.ScheduleId).ToList();
        Assert.Equal(2, shifts.Count);
        Assert.Equal(("5", Wall(2, 10, 7), clockedOut ? Wall(2, 10, 10, 40) : Wall(2, 10, 15)), (shifts[0].PersonId, shifts[0].StartDate, shifts[0].EndDate));
        Assert.Equal(("6", Wall(2, 10, 11), Wall(2, 10, 15)), (shifts[1].PersonId, shifts[1].StartDate, shifts[1].EndDate));
        Assert.Equal((SiteA, "published", "9"), (shifts[1].LocationId, shifts[1].Status.ToLowerInvariant(), shifts[1].CreatedBy));
        Assert.Equal("Accepted", db.ReplacementRequests.Single().Status);
    }

    [Fact]
    public async Task OnceTheRestIsTaken_NobodyElseIsAskedOrTakesIt()
    {
        _w.Person(7, "Rosa");
        AnaHasStarted();
        Assert.Equal(200, (await Accept()).StatusCode);

        Assert.Equal((400, (object?)"This shift was already covered."), await Open(_shift.ScheduleId));

        // One that was opened some other way is refused too.
        _w.Db.ReplacementRequests.Add(new ReplacementRequest { RequestId = 2, CompanyId = CompanyId, ShiftId = _shift.ScheduleId });
        await _w.Db.SaveChangesAsync();
        Assert.Equal(409, (await Sut(_w.NewContext()).AcceptAsync(CompanyId, 2, 7, false, Manager)).StatusCode);

        // Who leaves next is on the rest.
        var rest = _w.NewContext().Schedules.Single(s => s.ScheduleId != _shift.ScheduleId);
        Assert.Equal(201, (await Open(rest.ScheduleId)).Status);
    }

    [Fact]
    public async Task AShiftHandedOverBeforeItWasWorkedMayStillBeLeftHalfWay()
    {
        Assert.Equal(200, (await Accept()).StatusCode);
        _w.Clock.SetUtcNow(Utc(2, 10, 11));
        _w.Punch(6, "clockin", Utc(2, 10, 7), SiteA);
        await _w.Db.SaveChangesAsync();

        Assert.Equal(201, (await Open(_shift.ScheduleId)).Status);
    }

    [Fact]
    public async Task Accept_PartsAfterWhoeverLeft_GoWithTheRest()
    {
        ScheduleShift Part(int from, int to) => new()
        {
            ScheduleId = _shift.ScheduleId, CompanyId = CompanyId, PersonId = 5, LocationId = SiteA,
            StartDate = Wall(2, 10, from), EndDate = Wall(2, 10, to), Status = "published",
        };
        _w.Db.ScheduleShifts.AddRange(Part(7, 9), Part(10, 12), Part(13, 15));
        AnaHasStarted();
        _w.Punch(5, "clockout", Utc(2, 10, 10, 40), SiteA);

        Assert.Equal(200, (await Accept()).StatusCode);

        await using var db = _w.NewContext();
        var rest = db.Schedules.Single(s => s.ScheduleId != _shift.ScheduleId).ScheduleId;
        var parts = db.ScheduleShifts.OrderBy(p => p.StartDate).Select(p => new { p.ScheduleId, p.PersonId, p.EndDate }).ToList();
        Assert.Equal((_shift.ScheduleId, 5, Wall(2, 10, 9)), (parts[0].ScheduleId, parts[0].PersonId, parts[0].EndDate));
        Assert.Equal((_shift.ScheduleId, 5, Wall(2, 10, 10, 40)), (parts[1].ScheduleId, parts[1].PersonId, parts[1].EndDate));
        Assert.Equal((rest, 6, Wall(2, 10, 15)), (parts[2].ScheduleId, parts[2].PersonId, parts[2].EndDate));
    }

    [Fact]
    public async Task Accept_TellsACandidateNothingMeantForAManager()
    {
        await _w.Db.SaveChangesAsync();
        await new SeatRuleService(_w.Db, new PlannedShiftService(_w.Db, new CompanyTimeZoneService(_w.Db))).SetAsync(CompanyId, SiteA, true);
        _w.Db.ShiftEvents.Add(new ShiftEvent { CompanyId = CompanyId, PersonId = 6, EventType = "sick", EventDate = Utc(2, 10, 6) });
        await _w.Db.SaveChangesAsync();

        var candidate = await Sut().AcceptAsync(CompanyId, 1, 6, false, new ActingPerson(6, "cu-6"));
        var manager = await Accept();

        Assert.Equal("You can't take this shift. Ask your manager.", Assert.Single(candidate.Errors));
        Assert.Equal(ShiftChangeRules.Message(ShiftChangeRules.SeatMustBeFilled), Assert.Single(manager.Errors));
    }

    private async Task<(int? Status, object? Said)> Open(int shiftId)
    {
        _w.Db.CompanySettings.Single().AllowEmployeeShiftSwaps = true;
        await _w.Db.SaveChangesAsync();
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();
        var controller = new ReplacementRequestsController(_w.Db, NullLogger<ReplacementRequestsController>.Instance, mapper,
            new Mock<IPeopleService>().Object, new Mock<INotificationService>().Object, new Mock<IShiftOfferService>().Object, Sut(), new ActingPersonService(_w.Db), FakePush.Create(_w.Db));
        var result = (await controller.CreateReplacementRequest(CompanyId, new CreateReplacementRequestDto { ShiftId = shiftId })).Result as ObjectResult;
        return (result?.StatusCode, result?.Value);
    }

    [Fact]
    public async Task ARequestIsOpenedForAStartedShiftButNotForAnEndedOne()
    {
        AnaHasStarted();
        Assert.Equal(201, (await Open(_shift.ScheduleId)).Status);

        _w.Clock.SetUtcNow(Utc(2, 10, 15));
        Assert.Equal((400, (object?)"This shift has already ended, so a replacement can't be asked for."), await Open(_shift.ScheduleId));
    }

    [Fact]
    public async Task ARequestIsOnlyOpenedForTheCompanysOwnShift()
    {
        var theirs = _w.Schedule(50, Wall(2, 12, 7), Wall(2, 12, 15), SiteA);
        theirs.CompanyId = "88";

        Assert.Equal(404, (await Open(theirs.ScheduleId)).Status);
    }

    [Fact]
    public async Task Accept_IsRefusedForSomebodyWhoCannotFillAFixedSeat()
    {
        await _w.Db.SaveChangesAsync();
        await new SeatRuleService(_w.Db, new PlannedShiftService(_w.Db, new CompanyTimeZoneService(_w.Db))).SetAsync(CompanyId, SiteA, true);
        _w.Db.ShiftEvents.Add(new ShiftEvent { CompanyId = CompanyId, PersonId = 6, EventType = "sick", EventDate = Utc(2, 10, 6) });

        Assert.Equal(409, (await Accept()).StatusCode);
        await AssertNothingChanged();
    }

    [Fact]
    public async Task Accept_MovesScheduleToNewPerson()
    {
        _cache.Set($"schedules_{CompanyId}", "old");
        _w.Db.ScheduleShifts.Add(new ScheduleShift { ScheduleId = _shift.ScheduleId, CompanyId = CompanyId, PersonId = 5, LocationId = SiteA, StartDate = _shift.StartDate, EndDate = _shift.EndDate, Status = "published" });

        var result = await Accept();

        Assert.Equal(200, result.StatusCode);
        await using var db = _w.NewContext();
        var schedule = db.Schedules.Single();
        Assert.Equal("6", schedule.PersonId);
        Assert.Equal("9", schedule.UpdatedBy);
        Assert.Equal(6, db.ScheduleShifts.Single().PersonId);
        Assert.Equal(("Accepted", 6), (db.ReplacementRequests.Single().Status, db.ReplacementRequests.Single().AcceptedBy));
        Assert.False(_cache.TryGetValue($"schedules_{CompanyId}", out _));
    }

    [Fact]
    public async Task Accept_RuleError_ChangesNothing()
    {
        _w.Schedule(6, Wall(2, 10, 12), Wall(2, 10, 18), SiteB);

        var result = await Accept();

        Assert.Equal(409, result.StatusCode);
        Assert.Contains(result.Errors, e => e.Contains("overlaps"));
        await AssertNothingChanged();
    }

    [Fact]
    public async Task Accept_Warning_NeedsConfirmation()
    {
        _w.Db.CompanySettings.Single().MaximumConsecutiveWorkDays = 1;
        _w.Schedule(6, Wall(2, 9, 7), Wall(2, 9, 15), SiteB);

        var first = await Accept();
        Assert.Equal(409, first.StatusCode);
        Assert.Empty(first.Errors);
        Assert.Single(first.Warnings);
        await AssertNothingChanged();

        Assert.Equal(200, (await Accept(acceptWarnings: true)).StatusCode);
    }

    [Fact]
    public async Task Accept_PersonOnApprovedTimeOff_IsRefused()
    {
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { CompanyId = CompanyId, PersonId = 6, Type = "PTO", Status = "Approved", StartDate = Wall(2, 10, 0), EndDate = Wall(2, 10, 0) });

        Assert.Equal("This person has approved time off.", Assert.Single((await Accept()).Errors));
        await AssertNothingChanged();
    }

    [Fact]
    public async Task Accept_TimeOffOnTheDayBeforeOrOutsideThePartialHours_IsAllowed()
    {
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { CompanyId = CompanyId, PersonId = 6, Type = "PTO", Status = "Approved", StartDate = Utc(2, 9, 20, 30), EndDate = Utc(2, 9, 20, 30) });
        _w.Db.TimeOffRequests.Add(new TimeOffRequest
        {
            CompanyId = CompanyId, PersonId = 6, Type = "Personal", Status = "Approved", StartDate = Wall(2, 10, 0), EndDate = Wall(2, 10, 0),
            IsPartialDay = true, PartialStartTime = new TimeSpan(16, 0, 0), PartialEndTime = new TimeSpan(18, 0, 0),
        });

        Assert.Equal(200, (await Accept()).StatusCode);
    }

    [Fact]
    public async Task Accept_InactiveOrOtherCompanyPerson_IsRefused()
    {
        _w.Db.Persons.Single(p => p.PersonId == 6).Status = "Inactive";

        Assert.Equal(409, (await Accept()).StatusCode);
        Assert.Equal(404, (await Accept(personId: 50)).StatusCode);
        await AssertNothingChanged();
    }

    [Fact]
    public async Task Accept_VoidOrPastShift_IsRefused()
    {
        _shift.Status = "void";
        Assert.Equal(409, (await Accept()).StatusCode);

        _shift.Status = "published";
        // 3:00 PM in New York is 20:00 UTC: still running at 19:59, over at 20:00.
        _w.Clock.SetUtcNow(new DateTimeOffset(2027, 2, 10, 20, 0, 0, TimeSpan.Zero));
        Assert.Equal("This shift has already ended.", Assert.Single((await Accept()).Errors));
    }

    [Fact]
    public async Task Accept_SecondCaller_Gets409()
    {
        _w.Person(7, "Rosa");
        await _w.Db.SaveChangesAsync();
        await using var second = _w.NewContext();
        await second.ReplacementRequests.SingleAsync();
        await second.Schedules.SingleAsync();

        Assert.Equal(200, (await Accept()).StatusCode);
        var late = await Sut(second).AcceptAsync(CompanyId, 1, 7, false, Manager);

        Assert.Equal((409, "This shift was already covered."), (late.StatusCode, late.Errors[0]));
        await using var db = _w.NewContext();
        Assert.Equal("6", db.Schedules.Single().PersonId);
    }

    [Fact]
    public async Task Accept_ClosesTheOtherRequestsForTheShift()
    {
        _w.Person(7, "Rosa");
        _w.Db.ReplacementRequests.Add(new ReplacementRequest { RequestId = 2, CompanyId = CompanyId, ShiftId = _shift.ScheduleId });
        await _w.Db.SaveChangesAsync();
        await using var second = _w.NewContext();
        await second.ReplacementRequests.ToListAsync();
        await second.Schedules.SingleAsync();

        Assert.Equal(200, (await Accept()).StatusCode);
        Assert.Equal(409, (await Sut(second).AcceptAsync(CompanyId, 2, 7, false, Manager)).StatusCode);

        await using var db = _w.NewContext();
        Assert.Equal("6", db.Schedules.Single().PersonId);
        Assert.Equal("Cancelled", db.ReplacementRequests.Single(r => r.RequestId == 2).Status);
    }

    [Fact]
    public async Task Get_Works_WhenManagerApprovalIsRequired()
    {
        Assert.True(_w.Db.CompanySettings.Single().RequireManagerApprovalForSwaps);
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();
        var controller = new ReplacementRequestsController(_w.Db, NullLogger<ReplacementRequestsController>.Instance, mapper,
            new Mock<IPeopleService>().Object, new Mock<INotificationService>().Object, new Mock<IShiftOfferService>().Object, Sut(), new ActingPersonService(_w.Db), FakePush.Create(_w.Db));

        var result = await controller.GetReplacementRequest(CompanyId, 1);

        Assert.Equal(_shift.ScheduleId, Assert.IsType<ReplacementRequestDto>(Assert.IsType<OkObjectResult>(result.Result).Value).ShiftId);
    }
}
