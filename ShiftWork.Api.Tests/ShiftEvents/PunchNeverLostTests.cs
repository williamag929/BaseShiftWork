using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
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

/// <summary>A punch is counted or the office has it. It never just disappears.</summary>
public class PunchNeverLostTests
{
    private const string Company = "kept-co";
    private const int Ana = 1;
    private const int Site = 10;
    private const int Tagged = 11;
    private const string Tag = "tag-kept";
    private const string Ours = "https://shiftwork-photos.s3.us-east-1.amazonaws.com/a.jpg";

    private readonly string _database = Guid.NewGuid().ToString();
    private readonly IMapper _mapper = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfiles>()).CreateMapper();

    public PunchNeverLostTests()
    {
        using var db = Context();
        db.Companies.Add(new Company { CompanyId = Company, Name = "K", Address = "", PhoneNumber = "", Email = "k@example.test", TimeZone = "UTC" });
        db.Persons.Add(new Person { PersonId = Ana, CompanyId = Company, Name = "Ana", Email = "a@example.test", Status = "Active" });
        foreach (var id in new[] { Site, Tagged })
            db.Locations.Add(new Location
            {
                LocationId = id, CompanyId = Company, Name = $"Site {id}", Address = "", City = "", State = "", Country = "US",
                ZipCode = "00000", GeoCoordinates = "{}", RatioMax = 100, Status = "Active", TimeZone = "UTC",
                RequirePin = false, RequireNfc = id == Tagged, NfcTagKey = id == Site ? Tag : null,
            });
        db.SaveChanges();
    }

    private ShiftWorkContext Context() =>
        new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database).Options);

    private PeopleService People(ShiftWorkContext db) =>
        new(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object);

    private ShiftEventService ShiftEvents(ShiftWorkContext db) =>
        new(db, _mapper, People(db), new Mock<ICompanySettingsService>().Object);

    private static PhonePunchRequest Request(string type = "clockin", DateTime? at = null, int site = Site, DateTime? sentAt = null) => new()
    {
        EventLogId = Guid.NewGuid(), PersonId = Ana, EventType = type, EventDate = at ?? DateTime.UtcNow, LocationId = site,
        SentAt = sentAt, Device = "Pixel 8",
    };

    private async Task<PhonePunchResponse> Phone(PhonePunchRequest request, bool allowed = true)
    {
        await using var db = Context();
        return await new PhonePunchService(db, ShiftEvents(db), new ConfigurationBuilder().Build())
            .PunchAsync(Company, Ana, request, allowed);
    }

    private async Task<NfcPunchResponse> Tap(DateTime at, string tag = Tag, Guid? id = null, bool allowed = true, DateTime? sentAt = null)
    {
        await using var db = Context();
        var nfc = new NfcPunchService(db, ShiftEvents(db), People(db), new MemoryCache(new MemoryCacheOptions()));
        return await nfc.PunchAsync(Company, Ana,
            new NfcPunchRequest { TagKey = tag, EventLogId = id ?? Guid.NewGuid(), EventDate = at, SentAt = sentAt }, allowed);
    }

    private async Task Kiosk(string type, DateTime at, string? photo = null, List<KioskAnswerRequest>? answers = null)
    {
        await using var db = Context();
        await new KioskService(db, ShiftEvents(db)).ClockFromKioskAsync(Company, new KioskClockRequest
        {
            PersonId = Ana, EventType = type, LocationId = Site, EventDate = at, EventLogId = Guid.NewGuid(),
            PhotoUrl = photo, Answers = answers,
        });
    }

    private async Task<List<ShiftEvent>> Stored()
    {
        await using var db = Context();
        return await db.ShiftEvents.AsNoTracking().OrderBy(e => e.EventDate).ToListAsync();
    }

    private async Task<List<KioskRefusedPunch>> Held()
    {
        await using var db = Context();
        return await db.KioskRefusedPunches.AsNoTracking().ToListAsync();
    }

    private async Task Refused(PhonePunchRequest request, string code, string reason, bool allowed = true)
    {
        var refused = await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Phone(request, allowed));
        Assert.Equal(code, refused.Code);
        var held = Assert.Single(await Held());
        Assert.Equal(reason, held.Reason);
        Assert.Equal(request.EventLogId, held.EventLogId);
        Assert.Equal(request.EventDate!.Value, held.EventDate, TimeSpan.FromSeconds(1));

        // Sent again, it is neither counted nor listed twice.
        await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Phone(request, allowed));
        Assert.Single(await Held());
    }

    [Fact]
    public async Task ASiteThatNeedsItsTag_LeavesThePunchForTheOffice()
    {
        await Refused(Request(at: DateTime.UtcNow.AddHours(-2), site: Tagged), NfcRequiredException.Code, "nfc_required");
        Assert.Empty(await Stored());
    }

    [Fact]
    public async Task AnUnknownSite_LeavesThePunchForTheOffice() =>
        await Refused(Request(at: DateTime.UtcNow.AddHours(-2), site: 999), "SITE_NOT_FOUND", "unknown_site");

    [Fact]
    public async Task WithoutThePermissionAnyMore_ThePunchGoesToTheOffice() =>
        await Refused(Request(at: DateTime.UtcNow.AddHours(-2)), "punch_refused", "no_permission", allowed: false);

    [Fact]
    public async Task ALiveClockInWhileOnShift_Is409_AndTheOfficeHasIt()
    {
        await Phone(Request(at: DateTime.UtcNow.AddHours(-3)));

        await Refused(Request(), "ALREADY_ON_SHIFT", "already_in");
        Assert.Single(await Stored());
    }

    [Fact]
    public async Task ALiveClockOutWithoutAClockIn_Is409_AndTheOfficeHasIt() =>
        await Refused(Request("clockout"), "NOT_ON_SHIFT", "not_in");

    [Fact]
    public async Task ALateSecondClockIn_IsRecorded_AndTheStatusFollowsTheLatest()
    {
        await Phone(Request("clockout", DateTime.UtcNow.AddMinutes(-10)));
        await Phone(Request("clockin", DateTime.UtcNow.AddHours(-9)));

        Assert.Equal(2, (await Stored()).Count);
        await using var db = Context();
        Assert.Equal("OffShift", (await db.Persons.AsNoTracking().SingleAsync()).StatusShiftWork);
    }

    [Fact]
    public async Task APhoneWithAWrongClock_ClocksInAtTheRightTime()
    {
        var phoneNow = DateTime.UtcNow.AddHours(3);

        var result = await Phone(Request(at: phoneNow, sentAt: phoneNow));

        Assert.Equal(DateTime.UtcNow, result.EventDate, TimeSpan.FromSeconds(30));
        Assert.InRange(result.ClockOffsetSeconds, -3 * 3600 - 30, -3 * 3600 + 30);
        Assert.Contains("clockCorrectedSeconds", Assert.Single(await Stored()).EventObject);
    }

    [Fact]
    public async Task AKeptPunchFromAPhoneRunningBehind_IsMovedByTheSameAmount()
    {
        var behind = TimeSpan.FromHours(-2);
        var tapped = DateTime.UtcNow.AddHours(-5);

        var result = await Phone(Request(at: tapped + behind, sentAt: DateTime.UtcNow + behind));

        Assert.Equal(tapped, result.EventDate, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task ASmallDifference_IsNotTouched()
    {
        var phoneNow = DateTime.UtcNow.AddSeconds(70);

        var result = await Phone(Request(at: phoneNow, sentAt: phoneNow));

        Assert.Equal(0, result.ClockOffsetSeconds);
        Assert.Equal(phoneNow, result.EventDate, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task APhotoAddressThatIsNotOurs_IsNotKept()
    {
        var other = Request(at: DateTime.UtcNow.AddHours(-9));
        other.PhotoUrl = "https://example.test/x.jpg";
        var ours = Request("clockout", DateTime.UtcNow.AddHours(-1));
        ours.PhotoUrl = Ours;

        await Phone(other);
        await Phone(ours);

        Assert.Equal(new[] { null, Ours }, (await Stored()).Select(e => e.PhotoUrl));
    }

    [Fact]
    public async Task AnUnknownTag_LeavesTheTapForTheOffice()
    {
        var id = Guid.NewGuid();

        var refused = await Assert.ThrowsAsync<NfcPunchRejectedException>(() => Tap(DateTime.UtcNow.AddHours(-2), "no-such-tag", id));
        await Assert.ThrowsAsync<NfcPunchRejectedException>(() => Tap(DateTime.UtcNow.AddHours(-2), "no-such-tag", id));

        Assert.Equal("TAG_NOT_FOUND", refused.Code);
        Assert.Equal("unknown_tag", Assert.Single(await Held()).Reason);
    }

    [Fact]
    public async Task ATapWithoutThePermission_GoesToTheOffice()
    {
        var refused = await Assert.ThrowsAsync<NfcPunchRejectedException>(() => Tap(DateTime.UtcNow.AddHours(-2), allowed: false));

        Assert.Equal("punch_refused", refused.Code);
        Assert.Equal("no_permission", Assert.Single(await Held()).Reason);
        Assert.Empty(await Stored());
    }

    [Fact]
    public async Task ATagAfterABreak_ClocksOut()
    {
        await Tap(DateTime.UtcNow.AddHours(-6));
        await using (var db = Context())
        {
            db.ShiftEvents.Add(new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = Company, PersonId = Ana, EventType = "break_start", EventDate = DateTime.UtcNow.AddHours(-3), CreatedAt = DateTime.UtcNow });
            db.ShiftEvents.Add(new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = Company, PersonId = Ana, EventType = "break_end", EventDate = DateTime.UtcNow.AddHours(-2.5), CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        var result = await Tap(DateTime.UtcNow.AddHours(-1));

        Assert.Equal("clockout", result.EventType);
    }

    [Theory]
    [InlineData(180)]
    [InlineData(1)]
    public async Task ATagTapAndTheSamePunchOnTheTablet_CountOnce(int minutesAgo)
    {
        var at = DateTime.UtcNow.AddMinutes(-minutesAgo);
        await Kiosk("ClockIn", at);

        var tap = await Tap(at.AddSeconds(30));

        Assert.True(tap.Repeated);
        Assert.Equal("clockin", tap.EventType);
        Assert.Single(await Stored());
    }

    [Fact]
    public async Task TheTabletRepeatingAPhonePunch_AddsItsPhotoAndAnswers()
    {
        await using (var db = Context())
        {
            db.KioskQuestions.Add(new KioskQuestion { KioskQuestionId = 5, CompanyId = Company, QuestionText = "Ok?", QuestionType = "yesno", IsActive = true });
            await db.SaveChangesAsync();
        }
        var at = DateTime.UtcNow.AddMinutes(-20);
        await Phone(Request(at: at));

        await Kiosk("ClockIn", at.AddSeconds(20), Ours, new() { new KioskAnswerRequest { KioskQuestionId = 5, AnswerText = "yes" } });

        Assert.Equal(Ours, Assert.Single(await Stored()).PhotoUrl);
        await using var check = Context();
        Assert.Equal("yes", (await check.KioskAnswers.SingleAsync()).AnswerText);
    }

    [Fact]
    public async Task AnOlderAppsRefusedTime_IsAlsoForTheOffice()
    {
        await using var db = Context();
        var api = new ShiftEventsController(ShiftEvents(db), NullLogger<ShiftEventsController>.Instance, _mapper, new PunchCallerService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("personId", "1"), new Claim(ClaimTypes.NameIdentifier, "1") }, "test")) },
            },
        };

        var result = await api.CreateShiftEvent(Company, new ShiftEventDto
        {
            PersonId = Ana, EventType = "clock_in", EventDate = DateTime.UtcNow.AddHours(4), LocationId = Site,
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        var held = Assert.Single(await Held());
        Assert.Equal("future", held.Reason);
        Assert.Equal("clockin", held.EventType);
    }

    [Fact]
    public async Task TheOfficeSeesWhereItCameFrom_AndHowLate()
    {
        await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Phone(Request(at: DateTime.UtcNow.AddHours(-5), site: Tagged)));

        await using var db = Context();
        var listed = Assert.Single((await new KioskService(db, ShiftEvents(db)).GetRefusedPunchesAsync(Company)).Items);

        Assert.Equal("phone", listed.Source);
        Assert.Equal(5, listed.ArrivedLateHours);
    }

    private async Task Deactivate(Guid? account = null)
    {
        await using var db = Context();
        var ana = await db.Persons.SingleAsync();
        ana.Status = "Inactive";
        ana.AccountId = account;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task AKeptPunch_IsNeverMovedByMoreThanItsAge()
    {
        var phoneNow = DateTime.UtcNow.AddHours(-5);

        var result = await Phone(Request(at: phoneNow.AddMinutes(-10), sentAt: phoneNow));

        Assert.Equal(phoneNow, result.EventDate, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task LateIsToldByThePhonesOwnClock()
    {
        var phoneNow = DateTime.UtcNow.AddSeconds(100);

        // Looks a minute old to the server, but the phone kept it for three.
        await Phone(Request("clockout", phoneNow.AddMinutes(-3), sentAt: phoneNow));

        Assert.Single(await Stored());
        Assert.Empty(await Held());
    }

    [Fact]
    public async Task AnUnknownTagWithAnImpossibleTime_IsHeldToo()
    {
        await Assert.ThrowsAsync<NfcPunchRejectedException>(() => Tap(DateTime.UtcNow.AddDays(-10), "no-such-tag"));

        Assert.Single(await Held());
    }

    private async Task<IActionResult> OlderApp(DateTime at, Guid? id = null, string? photo = null)
    {
        await using var db = Context();
        var api = new ShiftEventsController(ShiftEvents(db), NullLogger<ShiftEventsController>.Instance, _mapper, new PunchCallerService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("personId", "1"), new Claim(ClaimTypes.NameIdentifier, "1") }, "test")) },
            },
        };
        return (await api.CreateShiftEvent(Company, new ShiftEventDto
        {
            EventLogId = id ?? Guid.Empty, PersonId = Ana, EventType = "clockin", EventDate = at, LocationId = Site, PhotoUrl = photo,
        })).Result!;
    }

    [Fact]
    public async Task AnOlderAppTryingAgain_IsListedOnce()
    {
        var at = DateTime.UtcNow.AddDays(-9);

        await OlderApp(at, photo: "https://example.test/x.jpg");
        await OlderApp(at.AddSeconds(20));
        await OlderApp(at, Guid.NewGuid());

        Assert.Null(Assert.Single(await Held()).PhotoUrl);
    }

    [Fact]
    public void TheOlderRoute_HasTheSameLimit() =>
        Assert.True(typeof(ShiftEventsController).GetMethod(nameof(ShiftEventsController.CreateShiftEvent))!
            .IsDefined(typeof(PhonePunchLimitAttribute), false));

    private async Task FillTheDay()
    {
        await using var db = Context();
        for (var i = 0; i < DevicePunches.MaxHeldPerDay; i++)
            db.KioskRefusedPunches.Add(new KioskRefusedPunch
            {
                CompanyId = Company, PersonId = Ana, EventLogId = Guid.NewGuid(), EventType = "clockin",
                EventDate = DateTime.UtcNow.AddDays(-30).AddHours(i), Reason = "too_old", RecordedAt = DateTime.UtcNow.AddHours(-1), Tablet = "t",
            });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task AnInactivePerson_IsHeldForTheOffice()
    {
        await Deactivate();

        await Refused(Request(at: DateTime.UtcNow.AddHours(-2)), "punch_refused", "inactive");
        Assert.Empty(await Stored());
    }

    [Fact]
    public async Task AnInactivePersonsTap_IsHeldForTheOffice()
    {
        await Deactivate();

        var refused = await Assert.ThrowsAsync<NfcPunchRejectedException>(() => Tap(DateTime.UtcNow.AddHours(-2)));

        Assert.Equal("punch_refused", refused.Code);
        Assert.Equal("inactive", Assert.Single(await Held()).Reason);
        Assert.Empty(await Stored());
    }

    // Their session is let in but gets no claims for the company, so the person is found by the account.
    private static ControllerContext Session(Guid account) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("iss", AccountAccessToken.Issuer), new Claim("sub", account.ToString()) }, "test")),
        },
    };

    [Fact]
    public async Task AnInactiveAccountsKeptPunch_IsHeldForTheOffice()
    {
        var account = Guid.NewGuid();
        await Deactivate(account);
        await using var db = Context();
        var api = new PhonePunchController(new PhonePunchService(db, ShiftEvents(db), new ConfigurationBuilder().Build()),
            TestAuthorization.Allowing(false), new PunchCallerService(db))
        { ControllerContext = Session(account) };

        var result = await api.Punch(Company, Request(at: DateTime.UtcNow.AddHours(-2)));

        Assert.Contains("punch_refused", System.Text.Json.JsonSerializer.Serialize(Assert.IsType<ObjectResult>(result.Result).Value));
        Assert.Equal("inactive", Assert.Single(await Held()).Reason);
    }

    [Fact]
    public async Task AnInactiveAccountsKeptTap_IsHeldForTheOffice()
    {
        var account = Guid.NewGuid();
        await Deactivate(account);
        await using var db = Context();
        var api = new NfcPunchController(new NfcPunchService(db, ShiftEvents(db), People(db), new MemoryCache(new MemoryCacheOptions())),
            NullLogger<NfcPunchController>.Instance, TestAuthorization.Allowing(false), new PunchCallerService(db))
        { ControllerContext = Session(account) };

        await api.Punch(Company, new NfcPunchRequest { TagKey = Tag, EventLogId = Guid.NewGuid(), EventDate = DateTime.UtcNow.AddHours(-2) });

        Assert.Equal("inactive", Assert.Single(await Held()).Reason);
    }

    [Fact]
    public async Task PastTheDaysLimit_ThePhoneKeepsThePunch()
    {
        await FillTheDay();

        var refused = await Assert.ThrowsAsync<PhonePunchRejectedException>(() => Phone(Request(at: DateTime.UtcNow.AddHours(-2), site: Tagged)));
        var tap = await Assert.ThrowsAsync<NfcPunchRejectedException>(() => Tap(DateTime.UtcNow.AddHours(-2), "no-such-tag"));

        Assert.Equal((429, "punch_try_later", 429), (refused.StatusCode, refused.Code, tap.StatusCode));
        Assert.Equal(DevicePunches.MaxHeldPerDay, (await Held()).Count);
    }

    [Fact]
    public async Task PastTheDaysLimit_TheTabletAndAnOlderAppAreToldToWait()
    {
        await FillTheDay();

        var tablet = await Assert.ThrowsAsync<KioskPunchRejectedException>(() => Kiosk("ClockIn", DateTime.UtcNow.AddDays(-9)));
        var older = await OlderApp(DateTime.UtcNow.AddDays(-9));

        Assert.Equal(429, tablet.StatusCode);
        Assert.Equal(429, Assert.IsType<ObjectResult>(older).StatusCode);
    }
}
