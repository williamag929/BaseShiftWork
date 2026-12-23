using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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

namespace ShiftWork.Api.Tests.ShiftEvents;

/// <summary>Punches the phone app keeps and sends later: the tablet's rules for the time and for sending again.</summary>
public class PhonePunchTests
{
    private const string Company = "phone-co";
    private const int Ana = 1;
    private const int Ben = 2;
    private const int Open = 10;
    private const int Tagged = 11;
    private const int Elsewhere = 20;

    private readonly string _database = Guid.NewGuid().ToString();
    private readonly IMapper _mapper = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfiles>()).CreateMapper();

    public PhonePunchTests()
    {
        using var db = Context();
        db.Companies.Add(new Company { CompanyId = Company, Name = "P", Address = "", PhoneNumber = "", Email = "p@example.test", TimeZone = "UTC" });
        db.Persons.Add(new Person { PersonId = Ana, CompanyId = Company, Name = "Ana", Email = "a@example.test", Status = "Active" });
        db.Persons.Add(new Person { PersonId = Ben, CompanyId = "other-co", Name = "Ben", Email = "b@example.test", Status = "Active" });
        AddSite(db, Open, Company, requireNfc: false);
        AddSite(db, Tagged, Company, requireNfc: true);
        AddSite(db, Elsewhere, "other-co", requireNfc: false);
        db.SaveChanges();
    }

    private static void AddSite(ShiftWorkContext db, int id, string companyId, bool requireNfc) => db.Locations.Add(new Location
    {
        LocationId = id, CompanyId = companyId, Name = $"Site {id}", Address = "", City = "", State = "", Country = "US",
        ZipCode = "00000", GeoCoordinates = "{}", RatioMax = 100, Status = "Active", TimeZone = "UTC", RequireNfc = requireNfc,
    });

    private ShiftWorkContext Context() =>
        new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database).Options);

    private PhonePunchService Sut(ShiftWorkContext db) => new(db, new ShiftEventService(db, _mapper,
        new PeopleService(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object),
        new Mock<ICompanySettingsService>().Object), new ConfigurationBuilder().Build());

    private static PhonePunchRequest Request(string type = "clockin", DateTime? at = null, Guid? id = null, int site = Open) => new()
    {
        EventLogId = id ?? Guid.NewGuid(), PersonId = Ana, EventType = type, EventDate = at, LocationId = site, Device = "Pixel 8",
    };

    private async Task<PhonePunchResponse> Send(PhonePunchRequest request)
    {
        await using var db = Context();
        return await Sut(db).PunchAsync(Company, Ana, request);
    }

    private async Task<int> Count()
    {
        await using var db = Context();
        return await db.ShiftEvents.CountAsync();
    }

    [Fact]
    public async Task AnswersSentWithAPunch_AreSavedOnceWithTheQuestionsWords()
    {
        await AskAsync();
        var request = Request(at: DateTime.UtcNow);
        request.Answers = Answers((1, new string('a', 600)), (2, "of another company"));

        await Send(request);
        await Send(request);
        // The same tap under another id: nothing more is recorded or answered.
        var again = Request(at: request.EventDate);
        again.Answers = Answers((1, "again"));
        await Send(again);

        await using var db = Context();
        var kept = Assert.Single(await db.KioskAnswers.ToListAsync());
        Assert.Equal((request.EventLogId, "Were you hurt?", 500), (kept.ShiftEventId, kept.QuestionText, kept.AnswerText.Length));
    }

    [Fact]
    public async Task ATabletPunchThatRepeatsAPhonePunch_AddsItsOwnAnswers()
    {
        await AskAsync();
        var phone = Request(at: DateTime.UtcNow);
        await Send(phone);

        await using (var db = Context())
            await new KioskService(db, new Mock<IShiftEventService>().Object).ClockFromKioskAsync(Company, new KioskClockRequest
            {
                PersonId = Ana, EventType = "ClockIn", LocationId = Open, EventLogId = Guid.NewGuid(), EventDate = phone.EventDate,
                Answers = Answers((1, "No"), (2, "of another company")),
            });

        await using var after = Context();
        var kept = Assert.Single(await after.KioskAnswers.ToListAsync());
        Assert.Equal((phone.EventLogId, "Were you hurt?", "No"), (kept.ShiftEventId, kept.QuestionText, kept.AnswerText));
        Assert.Equal(1, await Count());
    }

    [Fact]
    public async Task TheSameAnswersPostedAtOnce_AreKeptOnce()
    {
        await AskAsync();
        var punch = Request(at: DateTime.UtcNow);
        await Send(punch);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = Context();
            await new KioskService(db, new Mock<IShiftEventService>().Object).PostAnswersAsync(
                new List<KioskAnswer> { new() { ShiftEventId = punch.EventLogId, KioskQuestionId = 1, AnswerText = "No" } });
        }));

        await using var after = Context();
        Assert.Single(await after.KioskAnswers.ToListAsync());
    }

    [Fact]
    public async Task AHeldPunch_KeepsItsAnswersByTheSameRules()
    {
        await AskAsync();
        var request = Request(site: Tagged);
        request.Answers = Answers((1, new string('a', 600)), (2, "of another company"));

        await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(request));

        await using var db = Context();
        var held = await db.KioskRefusedPunches.SingleAsync();
        var kept = Assert.Single(System.Text.Json.JsonSerializer.Deserialize<List<GivenAnswer>>(held.AnswersJson!)!);
        Assert.Equal(("Were you hurt?", 500), (kept.QuestionText, kept.AnswerText.Length));
    }

    private static List<KioskAnswerRequest> Answers(params (int Id, string Text)[] given) =>
        given.Select(a => new KioskAnswerRequest { KioskQuestionId = a.Id, AnswerText = a.Text }).ToList();

    private async Task AskAsync()
    {
        await using var db = Context();
        db.KioskQuestions.AddRange(
            new KioskQuestion { KioskQuestionId = 1, CompanyId = Company, QuestionText = "Were you hurt?" },
            new KioskQuestion { KioskQuestionId = 2, CompanyId = "other-co", QuestionText = "Theirs" });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task APunchKeptForHours_IsStoredWithItsOwnTime()
    {
        var tapped = DateTime.UtcNow.AddHours(-6);

        var result = await Send(Request(at: tapped));

        Assert.Equal(tapped, result.EventDate, TimeSpan.FromMilliseconds(1));
        Assert.Equal(Open, result.LocationId);
        await using var db = Context();
        var stored = await db.ShiftEvents.SingleAsync();
        Assert.Equal(tapped, stored.EventDate, TimeSpan.FromMilliseconds(1));
        Assert.Equal("clockin", stored.EventType);
        Assert.Equal("Pixel 8", stored.KioskDevice);
        Assert.StartsWith("OnShift", (await db.Persons.SingleAsync(p => p.PersonId == Ana)).StatusShiftWork);
    }

    [Fact]
    public async Task SentAgain_ReturnsTheSamePunch_AndStoresOne()
    {
        var request = Request(at: DateTime.UtcNow.AddHours(-1));

        var first = await Send(request);
        var second = await Send(request);

        Assert.Equal(first.EventLogId, second.EventLogId);
        Assert.Equal(1, await Count());
    }

    [Fact]
    public async Task ASecondClockInHoursLater_IsRecorded_ForTheOfficeToCorrect()
    {
        await Send(Request(at: DateTime.UtcNow.AddHours(-5)));
        await Send(Request(at: DateTime.UtcNow.AddHours(-1)));

        Assert.Equal(2, await Count());
    }

    [Theory]
    [InlineData(-8 * 24, "too_old")]
    [InlineData(1, "future")]
    public async Task ATimeTheServerCannotBelieve_IsNotCounted_AndTheOfficeHasIt(int hours, string reason)
    {
        var request = Request(at: DateTime.UtcNow.AddHours(hours));

        for (var i = 0; i < 2; i++)
        {
            var refused = await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(request));
            Assert.Equal(403, refused.StatusCode);
            Assert.Equal("punch_refused", refused.Code);
        }

        Assert.Equal(0, await Count());
        await using var db = Context();
        var held = await db.KioskRefusedPunches.SingleAsync();
        Assert.Equal(reason, held.Reason);
        Assert.Equal(Company, held.CompanyId);
        Assert.Equal(Ana, held.PersonId);
    }

    [Fact]
    public async Task AnswersSentAfterThePunchWasHeld_AreKeptWithIt_OnceAndOnlyByItsOwner()
    {
        var request = Request("clockout", at: DateTime.UtcNow.AddDays(-9));
        await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(request));

        request.Answers = [new KioskAnswerRequest { KioskQuestionId = 1, AnswerText = "No" }];
        var again = await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(request));
        Assert.Equal("punch_refused", again.Code);
        request.Answers = [new KioskAnswerRequest { KioskQuestionId = 1, AnswerText = "changed" }];
        await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(request));

        await using var db = Context();
        var held = await db.KioskRefusedPunches.SingleAsync();
        Assert.Contains("\"No\"", held.AnswersJson);
        Assert.DoesNotContain("changed", held.AnswersJson);
    }

    [Fact]
    public async Task ASiteThatAsksForItsTag_RefusesTheButton()
    {
        var refused = await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(Request(site: Tagged)));

        Assert.Equal(NfcRequiredException.Code, refused.Code);
        Assert.Equal(0, await Count());
    }

    [Fact]
    public async Task ASiteOfAnotherCompany_IsRefused()
    {
        var refused = await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(Request(site: Elsewhere)));

        Assert.Equal(404, refused.StatusCode);
        Assert.Equal(0, await Count());
    }

    [Theory]
    [InlineData("")]
    [InlineData("sick")]
    public async Task OnlyClockInAndClockOut_AreTaken(string type)
    {
        var refused = await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Send(Request(type)));

        Assert.Equal(400, refused.StatusCode);
        Assert.Equal(0, await Count());
    }

    private static T Signed<T>(T controller, int? personId) where T : ControllerBase
    {
        var claims = personId is { } id ? new[] { new Claim("personId", id.ToString()) } : Array.Empty<Claim>();
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) },
        };
        return controller;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(7)]
    public async Task SomebodyElsesSession_RecordsNothing(int? signedIn)
    {
        var punches = new Mock<IPhonePunchService>(MockBehavior.Strict);

        var result = await Signed(new PhonePunchController(punches.Object, TestAuthorization.Allowing(), new Mock<IPunchCallerService>().Object), signedIn).Punch(Company, Request());

        Assert.Equal(403, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    private async Task<ActionResult<ShiftEventDto>> OldApp(DateTime at, string? eventObject = null)
    {
        await using var db = Context();
        var events = new ShiftEventService(db, _mapper,
            new PeopleService(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object),
            new Mock<ICompanySettingsService>().Object);
        var api = Signed(new ShiftEventsController(events, NullLogger<ShiftEventsController>.Instance, _mapper, new PunchCallerService(db)), Ana);
        ((ClaimsIdentity)api.User.Identity!).AddClaim(new Claim(ClaimTypes.NameIdentifier, Ana.ToString()));
        return await api.CreateShiftEvent(Company, new ShiftEventDto
        {
            EventLogId = Guid.NewGuid(), PersonId = Ana, EventType = "clockin", EventDate = at, EventObject = eventObject, LocationId = Open,
        });
    }

    [Theory]
    [InlineData(-8 * 24)]
    [InlineData(1)]
    public async Task AnOlderAppCannotSendSuchATimeEither(int hours)
    {
        var result = await OldApp(DateTime.UtcNow.AddHours(hours));

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(0, await Count());
    }

    [Fact]
    public async Task AnEntryTypedByAManagerForThemselves_CanStillBeOld()
    {
        await GiveAnaTheRightToCorrect();

        var result = await OldApp(DateTime.UtcNow.AddDays(-20), """{"manualClockIn":true}""");

        Assert.IsType<CreatedAtActionResult>(result.Result);
    }

    private async Task GiveAnaTheRightToCorrect()
    {
        await using var db = Context();
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-ana", Uid = "1", Email = "a@example.test", DisplayName = "Ana", CompanyId = Company, IsActive = true });
        var permission = new Permission { Key = "shift-events.update", Name = "Correct times" };
        var role = new Role { CompanyId = Company, Name = "Foreman", Description = "", Status = "Active" };
        db.AddRange(permission, role);
        await db.SaveChangesAsync();
        db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        db.UserRoles.Add(new UserRole { CompanyUserId = "cu-ana", CompanyId = Company, RoleId = role.RoleId });
        await db.SaveChangesAsync();
    }
}
