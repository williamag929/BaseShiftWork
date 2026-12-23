using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

public class KioskDeviceServiceTests
{
    private const string CoA = "company-a";
    private const string CoB = "company-b";

    private readonly ShiftWorkContext _context;
    private DateTime _now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private readonly KioskDeviceService _sut;

    public KioskDeviceServiceTests()
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>()
            .UseTestDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditInterceptor(Mock.Of<IHttpContextAccessor>()))
            .Options;
        _context = new ShiftWorkContext(options);
        _context.Companies.AddRange(
            new Company { CompanyId = CoA, Name = "A", Address = "", PhoneNumber = "", Email = "a@example.test", TimeZone = "UTC" },
            new Company { CompanyId = CoB, Name = "B", Address = "", PhoneNumber = "", Email = "b@example.test", TimeZone = "UTC" });
        _context.SaveChanges();
        _sut = new KioskDeviceService(_context, () => _now);
    }

    private async Task<(int Id, string Key)> Activated(string companyId, string name = "Front desk")
    {
        var code = await _sut.CreateAsync(companyId, name);
        var result = await _sut.ActivateAsync(code.Code, null);
        return (code.KioskDeviceId, result.Activation!.DeviceKey);
    }

    private static ClaimsPrincipal Anonymous => new(new ClaimsIdentity());

    private static ClaimsPrincipal PhoneSession(string companyId) => new(new ClaimsIdentity(new[]
    {
        new Claim("iss", ApiToken.Issuer),
        new Claim("companyId", companyId),
        new Claim(ClaimTypes.NameIdentifier, "7"),
        new Claim("personId", "7"),
    }, "test"));

    [Fact]
    public async Task Activate_GivesAKey_AndStoresOnlyItsHash()
    {
        var (_, key) = await Activated(CoA);

        var stored = await _context.KioskDevices.AsNoTracking().SingleAsync();
        Assert.True(key.Length >= 32);
        Assert.NotEqual(key, stored.KeyHash);
        Assert.Null(stored.CodeHash);
        Assert.Equal(CoA, stored.CompanyId);
        Assert.DoesNotContain(key, JsonSerializer.Serialize(await _context.AuditHistories.AsNoTracking().ToListAsync()));
        Assert.DoesNotContain(stored.KeyHash!, JsonSerializer.Serialize(await _context.AuditHistories.AsNoTracking().ToListAsync()));
    }

    [Fact]
    public async Task Code_WorksOnce()
    {
        var code = await _sut.CreateAsync(CoA, "Front desk");

        Assert.Equal(KioskActivationStatus.Ok, (await _sut.ActivateAsync(code.Code, null)).Status);
        Assert.Equal(KioskActivationStatus.InvalidCode, (await _sut.ActivateAsync(code.Code, null)).Status);
    }

    [Fact]
    public async Task Code_Expires()
    {
        var code = await _sut.CreateAsync(CoA, "Front desk");
        _now += KioskDeviceService.CodeLifetime + TimeSpan.FromSeconds(1);

        Assert.Equal(KioskActivationStatus.InvalidCode, (await _sut.ActivateAsync(code.Code, null)).Status);
    }

    [Fact]
    public async Task Code_IsAcceptedAsTypedByAPerson()
    {
        var code = await _sut.CreateAsync(CoA, "Front desk");

        var typed = " " + code.Code.ToLowerInvariant().Replace("-", " ") + " ";

        Assert.Equal(KioskActivationStatus.Ok, (await _sut.ActivateAsync(typed, null)).Status);
    }

    [Fact]
    public async Task Activate_AnInstalledTablet_RefusesACodeOfAnotherCompany_WithoutSpendingIt()
    {
        var code = await _sut.CreateAsync(CoB, "Theirs");

        Assert.Equal(KioskActivationStatus.OtherCompany, (await _sut.ActivateAsync(code.Code, CoA)).Status);
        Assert.Equal(KioskActivationStatus.Ok, (await _sut.ActivateAsync(code.Code, CoB)).Status);
    }

    [Fact]
    public async Task Key_OpensOnlyItsOwnCompany()
    {
        var (_, key) = await Activated(CoA);

        Assert.Equal(KioskAccess.Allowed, await _sut.CheckAsync(CoA, key, Anonymous));
        Assert.Equal(KioskAccess.KeyRefused, await _sut.CheckAsync(CoB, key, Anonymous));
        Assert.Equal(KioskAccess.KeyRefused, await _sut.CheckAsync(CoA, "not-a-key", Anonymous));
    }

    [Fact]
    public async Task SwitchedOffTablet_IsRefusedAtOnce_EvenWhenKeysAreNotRequired()
    {
        var (id, key) = await Activated(CoA);
        Assert.Equal(KioskAccess.Allowed, await _sut.CheckAsync(CoA, key, Anonymous));

        Assert.True(await _sut.RevokeAsync(CoA, id));

        Assert.Equal(KioskAccess.KeyRefused, await _sut.CheckAsync(CoA, key, Anonymous));
    }

    [Fact]
    public async Task SwitchingOffAPendingTablet_KillsItsCode()
    {
        var code = await _sut.CreateAsync(CoA, "Front desk");
        await _sut.RevokeAsync(CoA, code.KioskDeviceId);

        Assert.Equal(KioskActivationStatus.InvalidCode, (await _sut.ActivateAsync(code.Code, null)).Status);
    }

    [Fact]
    public async Task AnotherCompany_CannotSeeOrSwitchOffATablet()
    {
        var (id, key) = await Activated(CoA);

        Assert.Empty(await _sut.ListAsync(CoB));
        Assert.False(await _sut.RevokeAsync(CoB, id));
        Assert.Equal(KioskAccess.Allowed, await _sut.CheckAsync(CoA, key, Anonymous));
    }

    [Fact]
    public async Task WithoutAKey_TabletsKeepWorkingUntilTheCompanyRequiresOne()
    {
        Assert.Equal(KioskAccess.Allowed, await _sut.CheckAsync(CoA, null, Anonymous));

        await _sut.SetRequireKeyAsync(CoA, true);

        Assert.Equal(KioskAccess.ActivationRequired, await _sut.CheckAsync(CoA, null, Anonymous));
        Assert.Equal(KioskAccess.Allowed, await _sut.CheckAsync(CoB, null, Anonymous));
    }

    [Fact]
    public async Task SignedInUsers_DoNotNeedATabletKey_InTheirOwnCompanyOnly()
    {
        await _sut.SetRequireKeyAsync(CoA, true);
        await _sut.SetRequireKeyAsync(CoB, true);

        Assert.Equal(KioskAccess.Allowed, await _sut.CheckAsync(CoA, null, PhoneSession(CoA)));
        Assert.Equal(KioskAccess.ActivationRequired, await _sut.CheckAsync(CoB, null, PhoneSession(CoA)));
    }

    [Fact]
    public async Task SavingTheCompanySettings_DoesNotTurnTheRequirementOff()
    {
        await _sut.SetRequireKeyAsync(CoA, true);
        _context.ChangeTracker.Clear();
        var fromSettingsPage = await _context.CompanySettings.AsNoTracking().SingleAsync(s => s.CompanyId == CoA);
        fromSettingsPage.KioskRequireDeviceKey = false;

        await new CompanySettingsService(_context).UpdateSettings(fromSettingsPage);

        _context.ChangeTracker.Clear();
        Assert.True(await _sut.GetRequireKeyAsync(CoA));
    }

    [Fact]
    public async Task Check_RemembersWhenAndWhereTheTabletWasSeen_OnlyForASiteOfItsCompany()
    {
        _context.Locations.AddRange(
            new Location { LocationId = 1, CompanyId = CoA, Name = "Yard", Address = "", City = "", State = "", Country = "", ZipCode = "", GeoCoordinates = "", Status = "Active", TimeZone = "UTC" },
            new Location { LocationId = 2, CompanyId = CoB, Name = "Other", Address = "", City = "", State = "", Country = "", ZipCode = "", GeoCoordinates = "", Status = "Active", TimeZone = "UTC" });
        await _context.SaveChangesAsync();
        var (_, key) = await Activated(CoA);

        await _sut.CheckAsync(CoA, key, Anonymous, locationId: 1);
        await _sut.CheckAsync(CoA, key, Anonymous, locationId: 2);

        var device = Assert.Single(await _sut.ListAsync(CoA));
        Assert.Equal(_now, device.LastSeenAt);
        Assert.Equal("Yard", device.LocationName);
    }

    [Fact]
    public async Task Answers_AreAcceptedOnlyForPunchesAndQuestionsOfTheCallersCompany()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        _context.ShiftEvents.AddRange(
            new ShiftEvent { EventLogId = mine, CompanyId = "1", PersonId = 7, EventType = "clockout", EventDate = _now },
            new ShiftEvent { EventLogId = theirs, CompanyId = "2", PersonId = 8, EventType = "clockout", EventDate = _now });
        _context.KioskQuestions.AddRange(
            new KioskQuestion { KioskQuestionId = 1, CompanyId = "1", QuestionText = "Q", QuestionType = "yes_no" },
            new KioskQuestion { KioskQuestionId = 2, CompanyId = "2", QuestionText = "Q", QuestionType = "yes_no" });
        await _context.SaveChangesAsync();
        _context.Persons.Add(new Person { PersonId = 7, CompanyId = "1", Name = "Me", Email = "me@x.com", Status = "Active" });
        await _context.SaveChangesAsync();
        List<KioskAnswer> Answer(Guid punch, int question) => new() { new KioskAnswer { ShiftEventId = punch, KioskQuestionId = question, AnswerText = "yes" } };

        Assert.True(await _sut.AnswersBelongToCallerAsync(Answer(mine, 1), PhoneSession("1")));
        Assert.False(await _sut.AnswersBelongToCallerAsync(Answer(theirs, 2), PhoneSession("1")));
        Assert.False(await _sut.AnswersBelongToCallerAsync(Answer(mine, 2), PhoneSession("1")));
        Assert.False(await _sut.AnswersBelongToCallerAsync(Answer(Guid.NewGuid(), 1), PhoneSession("1")));
        // A question deleted while the answer was on its way: the answer is kept.
        Assert.True(await _sut.AnswersBelongToCallerAsync(Answer(mine, 999_999), PhoneSession("1")));
    }

    [Fact]
    public async Task Answers_OfAColleaguesPunch_NeedAManager()
    {
        var theirs = Guid.NewGuid();
        _context.Persons.AddRange(
            new Person { PersonId = 7, CompanyId = "1", Name = "Me", Email = "me@x.com", Status = "Active" },
            new Person { PersonId = 8, CompanyId = "1", Name = "Them", Email = "them@x.com", Status = "Active" });
        _context.ShiftEvents.Add(new ShiftEvent { EventLogId = theirs, CompanyId = "1", PersonId = 8, EventType = "clockout", EventDate = _now });
        _context.KioskQuestions.Add(new KioskQuestion { KioskQuestionId = 1, CompanyId = "1", QuestionText = "Q", QuestionType = "yes_no" });
        await _context.SaveChangesAsync();
        var answers = new List<KioskAnswer> { new() { ShiftEventId = theirs, KioskQuestionId = 1, AnswerText = "yes" } };

        Assert.False(await _sut.AnswersBelongToCallerAsync(answers, PhoneSession("1")));

        _context.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-7", Uid = "7", Email = "me@x.com", DisplayName = "Me", CompanyId = "1" });
        _context.Roles.Add(new Role { RoleId = 90, Name = "Foreman", Description = "", CompanyId = "1" });
        _context.Permissions.Add(new Permission { PermissionId = 90, Key = "shift-events.update", Name = "Update" });
        _context.RolePermissions.Add(new RolePermission { RoleId = 90, PermissionId = 90 });
        _context.UserRoles.Add(new UserRole { CompanyUserId = "cu-7", RoleId = 90, CompanyId = "1" });
        await _context.SaveChangesAsync();

        Assert.True(await _sut.AnswersBelongToCallerAsync(answers, PhoneSession("1")));
    }

    [Theory]
    [InlineData("shift-events.update", true)]
    [InlineData("shift-events.create", false)]
    [InlineData("shift-events.read", false)]
    public async Task Answers_ForSomebodyElse_NeedARoleThatMayCorrectPunches(string permission, bool allowed)
    {
        var theirs = Guid.NewGuid();
        _context.ShiftEvents.Add(new ShiftEvent { EventLogId = theirs, CompanyId = "1", PersonId = 8, EventType = "clockout", EventDate = _now });
        _context.KioskQuestions.Add(new KioskQuestion { KioskQuestionId = 1, CompanyId = "1", QuestionText = "Q", QuestionType = "yes_no" });
        _context.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-7", Uid = "7", Email = "desk@x.com", DisplayName = "Desk", CompanyId = "1" });
        _context.Roles.Add(new Role { RoleId = 91, Name = "Desk", Description = "", CompanyId = "1" });
        _context.Permissions.Add(new Permission { PermissionId = 91, Key = permission, Name = permission });
        _context.RolePermissions.Add(new RolePermission { RoleId = 91, PermissionId = 91 });
        _context.UserRoles.Add(new UserRole { CompanyUserId = "cu-7", RoleId = 91, CompanyId = "1" });
        await _context.SaveChangesAsync();

        Assert.Equal(allowed, await _sut.AnswersBelongToCallerAsync(
            new List<KioskAnswer> { new() { ShiftEventId = theirs, KioskQuestionId = 1, AnswerText = "yes" } }, PhoneSession("1")));
    }

    [Fact]
    public async Task CompanyId_IsComparedWithoutLookingAtCase()
    {
        var code = await _sut.CreateAsync(CoA, "Front desk");

        var activated = await _sut.ActivateAsync(code.Code, CoA.ToUpperInvariant());

        Assert.Equal(KioskActivationStatus.Ok, activated.Status);
        Assert.Equal(KioskAccess.Allowed, await _sut.CheckAsync(CoA.ToUpperInvariant(), activated.Activation!.DeviceKey, Anonymous));
    }
}
