using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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

/// <summary>Who may write whose times through POST shiftevents.</summary>
public class OwnPunchOnlyTests
{
    private const string Company = "own-co";
    private const int Ana = 1;
    private const int Ben = 2;
    private const int Boss = 3;
    private const int Site = 10;

    private readonly string _database = Guid.NewGuid().ToString();
    private readonly Guid _anasAccount = Guid.NewGuid();
    private readonly IMapper _mapper = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfiles>()).CreateMapper();

    public OwnPunchOnlyTests()
    {
        using var db = Context();
        db.Companies.Add(new Company { CompanyId = Company, Name = "O", Address = "", PhoneNumber = "", Email = "o@example.test", TimeZone = "UTC" });
        db.Persons.Add(new Person { PersonId = Ana, CompanyId = Company, Name = "Ana", Email = "ana@example.test", Status = "Active", AccountId = _anasAccount });
        db.Persons.Add(new Person { PersonId = Ben, CompanyId = Company, Name = "Ben", Email = "ben@example.test", Status = "Active" });
        db.Persons.Add(new Person { PersonId = Boss, CompanyId = Company, Name = "Boss", Email = "boss@example.test", Status = "Active" });
        db.Locations.Add(new Location
        {
            LocationId = Site, CompanyId = Company, Name = "Site", Address = "", City = "", State = "", Country = "US",
            ZipCode = "00000", GeoCoordinates = "{}", RatioMax = 100, Status = "Active", TimeZone = "UTC",
        });
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-boss", Uid = "boss-uid", Email = "boss@example.test", DisplayName = "Boss", CompanyId = Company, IsActive = true });
        var permission = new Permission { Key = "shift-events.update", Name = "Correct times" };
        var role = new Role { CompanyId = Company, Name = "Foreman", Description = "", Status = "Active" };
        db.AddRange(permission, role);
        db.SaveChanges();
        db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        db.UserRoles.Add(new UserRole { CompanyUserId = "cu-boss", CompanyId = Company, RoleId = role.RoleId });
        db.SaveChanges();
    }

    private ShiftWorkContext Context() =>
        new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database).Options);

    private static Claim[] PhoneOfAna => new[] { new Claim("personId", Ana.ToString()) };

    private static Claim[] Manager => new[] { new Claim(ClaimTypes.NameIdentifier, "boss-uid") };

    private async Task<ActionResult<ShiftEventDto>> Post(Claim[] who, ShiftEventDto punch)
    {
        await using var db = Context();
        var events = new ShiftEventService(db, _mapper,
            new PeopleService(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object),
            new Mock<ICompanySettingsService>().Object);
        var api = new ShiftEventsController(events, NullLogger<ShiftEventsController>.Instance, _mapper, new PunchCallerService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(who, "test")) },
            },
        };
        return await api.CreateShiftEvent(Company, punch);
    }

    private static ShiftEventDto Punch(int person, string type = "clockin", DateTime? at = null, string? eventObject = null) => new()
    {
        EventLogId = Guid.NewGuid(), PersonId = person, EventType = type, EventDate = at ?? DateTime.UtcNow,
        EventObject = eventObject, LocationId = Site,
    };

    private async Task<List<ShiftEvent>> Stored()
    {
        await using var db = Context();
        return await db.ShiftEvents.AsNoTracking().ToListAsync();
    }

    private static int? Status(ActionResult<ShiftEventDto> result) => (result.Result as ObjectResult)?.StatusCode;

    [Theory]
    [InlineData("clockin")]
    [InlineData("clockout")]
    [InlineData("sick")]
    public async Task AnEmployeeCannotWriteForSomebodyElse(string type)
    {
        var result = await Post(PhoneOfAna, Punch(Ben, type));

        Assert.Equal(403, Status(result));
        Assert.Contains("other_person", System.Text.Json.JsonSerializer.Serialize(((ObjectResult)result.Result!).Value));
        Assert.Empty(await Stored());
    }

    [Theory]
    [InlineData("sick")]
    [InlineData("timeoff")]
    [InlineData("TimeOff")]
    public async Task LeaveIsNotReportedOnThisRouteByWhoMayNotCorrect(string type)
    {
        var result = await Post(PhoneOfAna, Punch(Ana, type));

        Assert.Equal(403, Status(result));
        Assert.Contains("no_permission", System.Text.Json.JsonSerializer.Serialize(((ObjectResult)result.Result!).Value));
        Assert.Empty(await Stored());
    }

    [Fact]
    public async Task WhoMayCorrectStillReportsSomebodySick()
    {
        var result = await Post(Manager, Punch(Ben, "sick"));

        Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.Equal("sick", Assert.Single(await Stored()).EventType);
    }

    [Fact]
    public async Task AnEmployeeCannotSendAnOldTimeByCallingItManual()
    {
        var result = await Post(PhoneOfAna, Punch(Ana, at: DateTime.UtcNow.AddDays(-20), eventObject: """{"manualClockIn":true}"""));

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(await Stored());
    }

    [Theory]
    [InlineData("clockin", """{"manualClockIn":true}""")]
    [InlineData("clockout", """{"manualClockOut":true}""")]
    public async Task AnEmployeeCannotRepeatAPunchByCallingItManual(string type, string flag)
    {
        // Off shift to start with: a clock-out has nothing to close, and a second clock-in repeats the first.
        if (type == "clockin") await Post(PhoneOfAna, Punch(Ana, at: DateTime.UtcNow.AddMinutes(-2)));
        var before = (await Stored()).Count;

        var result = await Post(PhoneOfAna, Punch(Ana, type, eventObject: flag));

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Equal(before, (await Stored()).Count);
    }

    [Fact]
    public async Task WhatOnlyACorrectionWrites_IsDroppedFromAnEmployeesPunch()
    {
        var result = await Post(PhoneOfAna, Punch(Ana,
            eventObject: """{"locationId":10,"ManualClockIn":true,"autoClockOut":true,"breakMinutes":0}"""));

        Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.Equal("""{"locationId":10}""", Assert.Single(await Stored()).EventObject);
    }

    [Fact]
    public async Task AnOlderAppStillClocksItsOwnPerson()
    {
        var clockIn = await Post(PhoneOfAna, new ShiftEventDto
        {
            PersonId = Ana, EventType = "clock_in", EventDate = DateTime.UtcNow, Description = "Mobile clock in", KioskDevice = "iPhone",
        });

        Assert.IsType<CreatedAtActionResult>(clockIn.Result);
        Assert.Equal("clockin", Assert.Single(await Stored()).EventType);
    }

    [Fact]
    public async Task AnAccountSession_ClocksItsOwnPerson()
    {
        var result = await Post(new[] { new Claim("iss", AccountAccessToken.Issuer), new Claim("sub", _anasAccount.ToString()) }, Punch(Ana));

        Assert.IsType<CreatedAtActionResult>(result.Result);
    }

    [Fact]
    public async Task ASessionKnownByItsVerifiedEmail_ClocksItsOwnPerson()
    {
        var result = await Post(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "ben-uid"), new Claim("email", "ben@example.test"), new Claim("email_verified", "true"),
        }, Punch(Ben));

        Assert.IsType<CreatedAtActionResult>(result.Result);
    }

    [Fact]
    public async Task WhoMayCorrectTimes_CanStillEnterAnOldOneForSomebodyElse()
    {
        var result = await Post(Manager, Punch(Ben, at: DateTime.UtcNow.AddDays(-20), eventObject: """{"manualClockIn":true}"""));

        Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.Contains("manualClockIn", Assert.Single(await Stored()).EventObject);
    }
}
