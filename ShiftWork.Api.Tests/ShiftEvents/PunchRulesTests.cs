using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.ShiftEvents;

/// <summary>One set of rules for a punch, whichever way and with whichever sign-in it arrives.</summary>
public class PunchRulesTests
{
    private const string Company = "rules-co";
    private const string Elsewhere = "rules-other";
    private const int Ana = 1;
    private const int Gone = 2;
    private const int Boss = 3;
    private const int Site = 10;
    private const int Tagged = 11;

    private readonly string _database = Guid.NewGuid().ToString();
    private readonly Guid _anasAccount = Guid.NewGuid();
    private readonly IMapper _mapper = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfiles>()).CreateMapper();

    public PunchRulesTests()
    {
        using var db = Context();
        db.Companies.Add(new Company { CompanyId = Company, Name = "R", Address = "", PhoneNumber = "", Email = "r@example.test", TimeZone = "UTC" });
        db.Persons.Add(new Person { PersonId = Ana, CompanyId = Company, Name = "Ana", Email = "ana@example.test", Status = "Active", AccountId = _anasAccount });
        db.Persons.Add(new Person { PersonId = Gone, CompanyId = Company, Name = "Gus", Email = "gus@example.test", Status = "Inactive" });
        db.Persons.Add(new Person { PersonId = Boss, CompanyId = Company, Name = "Boss", Email = "boss@example.test", Status = "Active" });
        foreach (var id in new[] { Site, Tagged })
            db.Locations.Add(new Location
            {
                LocationId = id, CompanyId = Company, Name = $"Site {id}", Address = "", City = "", State = "", Country = "US",
                ZipCode = "00000", GeoCoordinates = "{}", RatioMax = 100, Status = "Active", TimeZone = "UTC",
                RequirePin = false, RequireNfc = id == Tagged,
            });
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-boss", Uid = "boss-uid", Email = "boss@example.test", DisplayName = "Boss", CompanyId = Company, IsActive = true });
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-off", Uid = "off-uid", Email = "off@example.test", DisplayName = "Off", CompanyId = Company, IsActive = false });
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-far", Uid = "far-uid", Email = "far@example.test", DisplayName = "Far", CompanyId = Company, IsActive = true });
        var permission = new Permission { Key = "shift-events.update", Name = "Correct times" };
        var role = new Role { CompanyId = Company, Name = "Foreman", Description = "", Status = "Active" };
        var theirs = new Role { CompanyId = Elsewhere, Name = "Foreman", Description = "", Status = "Active" };
        db.AddRange(permission, role, theirs);
        db.SaveChanges();
        db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        db.RolePermissions.Add(new RolePermission { RoleId = theirs.RoleId, PermissionId = permission.PermissionId });
        db.UserRoles.Add(new UserRole { CompanyUserId = "cu-boss", CompanyId = Company, RoleId = role.RoleId });
        db.UserRoles.Add(new UserRole { CompanyUserId = "cu-off", CompanyId = Company, RoleId = role.RoleId });
        db.UserRoles.Add(new UserRole { CompanyUserId = "cu-far", CompanyId = Elsewhere, RoleId = theirs.RoleId });
        db.SaveChanges();
    }

    private ShiftWorkContext Context() =>
        new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database).Options);

    private ShiftEventService ShiftEvents(ShiftWorkContext db) =>
        new(db, _mapper, new PeopleService(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object),
            new Mock<ICompanySettingsService>().Object);

    private static Claim[] Phone(int person) => new[] { new Claim("personId", person.ToString()) };

    private Claim[] AnasAccount => new[] { new Claim("iss", AccountAccessToken.Issuer), new Claim("sub", _anasAccount.ToString()) };

    private static Claim[] Manager => new[] { new Claim(ClaimTypes.NameIdentifier, "boss-uid") };

    private static ClaimsPrincipal Signed(Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    private async Task<ActionResult<ShiftEventDto>> Post(Claim[] who, ShiftEventDto punch)
    {
        await using var db = Context();
        var api = new ShiftEventsController(ShiftEvents(db), NullLogger<ShiftEventsController>.Instance, _mapper, new PunchCallerService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = Signed(who) } },
        };
        return await api.CreateShiftEvent(Company, punch);
    }

    private static ShiftEventDto Punch(int person, string type = "clockin", DateTime? at = null, string? eventObject = null, int site = Site) => new()
    {
        EventLogId = Guid.NewGuid(), PersonId = person, EventType = type, EventDate = at ?? DateTime.UtcNow,
        EventObject = eventObject, LocationId = site,
    };

    private async Task<List<ShiftEvent>> Stored()
    {
        await using var db = Context();
        return await db.ShiftEvents.AsNoTracking().ToListAsync();
    }

    private async Task<List<KioskRefusedPunch>> Held()
    {
        await using var db = Context();
        return await db.KioskRefusedPunches.AsNoTracking().ToListAsync();
    }

    private static string Answer(ActionResult<ShiftEventDto> result) => JsonSerializer.Serialize(((ObjectResult)result.Result!).Value);

    [Theory]
    [InlineData("clockin")]
    [InlineData("startBreak")]
    public async Task AnInactivePersonsPunch_IsHeldOnce_OnTheOlderRoute(string type)
    {
        var punch = Punch(Gone, type);

        var first = await Post(Phone(Gone), punch);
        var again = await Post(Phone(Gone), punch);

        Assert.Equal(403, ((ObjectResult)first.Result!).StatusCode);
        Assert.Contains("punch_refused", Answer(first));
        Assert.Contains("punch_refused", Answer(again));
        Assert.Empty(await Stored());
        Assert.Equal("inactive", Assert.Single(await Held()).Reason);
    }

    [Fact]
    public async Task AnInactivePersonClockedOnTheWebKiosk_IsHeld()
    {
        await Post(Manager, Punch(Gone));

        Assert.Empty(await Stored());
        Assert.Equal("inactive", Assert.Single(await Held()).Reason);
    }

    [Fact]
    public async Task ACorrectionForAnInactivePerson_IsStillEntered()
    {
        var result = await Post(Manager, Punch(Gone, at: DateTime.UtcNow.AddDays(-2), eventObject: """{"manualClockIn":true}"""));

        Assert.IsType<CreatedAtActionResult>(result.Result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task AnInactivePersonsKioskPunch_IsHeld_LiveOrQueued(int hours)
    {
        await using (var db = Context())
        {
            await Assert.ThrowsAsync<KioskPunchRejectedException>(() => new KioskService(db, ShiftEvents(db))
                .ClockFromKioskAsync(Company, new KioskClockRequest
                {
                    PersonId = Gone, EventType = "ClockIn", LocationId = Site, EventLogId = Guid.NewGuid(),
                    EventDate = DateTime.UtcNow.AddHours(hours),
                }));
        }

        Assert.Empty(await Stored());
        Assert.Equal("inactive", Assert.Single(await Held()).Reason);
    }

    [Fact]
    public async Task AnInactivePersonsKeptPunch_IsHeldAsInactive_WhateverElseIsWrongWithIt()
    {
        await using (var db = Context())
        {
            var phone = new PhonePunchService(db, ShiftEvents(db), new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
            await Assert.ThrowsAsync<PhonePunchRejectedException>(() => phone.PunchAsync(Company, Gone, new PhonePunchRequest
            {
                EventLogId = Guid.NewGuid(), PersonId = Gone, EventType = "clockin", EventDate = DateTime.UtcNow.AddDays(-20), LocationId = Site,
            }));
        }

        Assert.Equal("inactive", Assert.Single(await Held()).Reason);
    }

    [Theory]
    [InlineData("startBreak")]
    [InlineData("break_end")]
    public async Task TheTimeLimit_CoversBreaks_ForThoseWhoCannotCorrect(string type)
    {
        var result = await Post(Phone(Ana), Punch(Ana, type, DateTime.UtcNow.AddDays(-20)));

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(await Stored());
        Assert.Equal("too_old", Assert.Single(await Held()).Reason);
    }

    [Theory]
    [InlineData(-10, "break_late")]
    [InlineData(10, "future")]
    public async Task ABreakNotMadeNow_IsHeld_WhenSentByWhoCannotCorrect(int minutes, string reason)
    {
        var result = await Post(Phone(Ana), Punch(Ana, "startBreak", DateTime.UtcNow.AddMinutes(minutes)));

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(await Stored());
        Assert.Equal(reason, Assert.Single(await Held()).Reason);
    }

    [Fact]
    public async Task ABreakMadeNow_OrEnteredByWhoMayCorrect_IsRecorded()
    {
        var now = await Post(Phone(Ana), Punch(Ana, "startBreak", DateTime.UtcNow.AddSeconds(-40)));
        var entered = await Post(Manager, Punch(Ana, "endBreak", DateTime.UtcNow.AddMinutes(-30)));

        Assert.IsType<CreatedAtActionResult>(now.Result);
        Assert.IsType<CreatedAtActionResult>(entered.Result);
    }

    [Theory]
    [InlineData("""{"note":{"manualClockIn":true}}""")]
    [InlineData("""["manualClockIn"]""")]
    public async Task OnlyAMarkTheHoursRead_MakesATypedEntry(string eventObject)
    {
        var result = await Post(Phone(Boss), Punch(Boss, at: DateTime.UtcNow.AddDays(-20), eventObject: eventObject));
        var asManager = await Post(new[] { new Claim("personId", Boss.ToString()), new Claim(ClaimTypes.NameIdentifier, "boss-uid") },
            Punch(Boss, at: DateTime.UtcNow.AddDays(-20), eventObject: eventObject));

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.IsType<BadRequestObjectResult>(asManager.Result);
    }

    [Theory]
    [InlineData("manualCloc\u212AIn")]
    [InlineData("AUTOCLOCKOUT")]
    public void AMarkTheHoursWouldRead_IsAlsoRemoved(string key)
    {
        Assert.Equal("{}", PunchMarks.Remove($$"""{"{{key}}":true}"""));
    }

    [Fact]
    public async Task TheTagRule_AppliesToYourOwnPunch_WithAnySignIn()
    {
        var result = await Post(AnasAccount, Punch(Ana, site: Tagged));

        Assert.Equal(403, ((ObjectResult)result.Result!).StatusCode);
        Assert.Contains("NFC_REQUIRED", Answer(result));
        Assert.Empty(await Stored());
    }

    [Fact]
    public async Task OnlyAPhotoUploadedHere_IsKept_WithAnySignIn()
    {
        var punch = Punch(Ana);
        punch.PhotoUrl = "https://example.test/x.jpg";

        await Post(AnasAccount, punch);

        Assert.Null(Assert.Single(await Stored()).PhotoUrl);
    }

    [Fact]
    public async Task AnEmployeeCannotMarkAFlagAsReviewed()
    {
        var punch = Punch(Ana);
        punch.GeofenceStatus = "Inside";
        punch.GeofenceReviewedAt = DateTime.UtcNow;
        punch.GeofenceReviewedByPersonId = Boss;

        await Post(Phone(Ana), punch);

        var stored = Assert.Single(await Stored());
        Assert.Null(stored.GeofenceReviewedAt);
        Assert.Null(stored.GeofenceReviewedByPersonId);
    }

    private async Task<PunchCaller> Caller(string companyId, params Claim[] claims)
    {
        await using var db = Context();
        return await new PunchCallerService(db).ResolveAsync(Signed(claims), companyId);
    }

    [Fact]
    public async Task AMemberKnownByEmail_IsThatPersonAndMayCorrect()
    {
        var caller = await Caller(Company, new Claim(ClaimTypes.NameIdentifier, "another-uid"), new Claim("email", "boss@example.test"),
            new Claim("email_verified", "true"));

        Assert.Equal(new PunchCaller(Boss, true), caller);
    }

    [Theory]
    [InlineData("off-uid")]
    [InlineData("far-uid")]
    public async Task AnInactiveMember_OrARoleOfAnotherCompany_MayNotCorrect(string uid)
    {
        Assert.False((await Caller(Company, new Claim(ClaimTypes.NameIdentifier, uid))).MayCorrect);
    }

    [Fact]
    public async Task AnAccountWithoutClaimsForTheCompany_IsLimitedByItself()
    {
        using var limiter = new KioskClockLimiter();
        var services = new ServiceCollection().AddSingleton(limiter).BuildServiceProvider();
        var account = Signed(AnasAccount);
        var statuses = new List<int?>();

        for (var i = 0; i <= KioskClockLimiter.PerMinute; i++)
        {
            var http = new DefaultHttpContext { User = account, RequestServices = services };
            var action = new ActionContext(http, new RouteData(new RouteValueDictionary { ["companyId"] = Company }), new ActionDescriptor());
            var context = new ActionExecutingContext(action, new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
            await new PhonePunchLimitAttribute().OnActionExecutionAsync(context,
                () => Task.FromResult(new ActionExecutedContext(action, new List<IFilterMetadata>(), new object())));
            statuses.Add((context.Result as ObjectResult)?.StatusCode);
        }

        Assert.All(statuses.Take(KioskClockLimiter.PerMinute), Assert.Null);
        Assert.Equal(429, statuses[^1]);
    }
}
