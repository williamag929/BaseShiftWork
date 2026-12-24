using Microsoft.AspNetCore.Http;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

/// <summary>Nobody approves their own hours while somebody else in the company can.</summary>
public class OwnHoursTests : IDisposable
{
    private const string Permission = "shift-summary-approvals.update";
    private const string OtherCompany = "88";
    private static readonly ActingPerson Ana = new(5, "cu-ana");
    private readonly WorkedTimeWorld _w = new();

    public OwnHoursTests()
    {
        _w.Db.Companies.Add(new Company { CompanyId = OtherCompany, Name = "Other", Address = "", PhoneNumber = "", Email = "o@x.com", TimeZone = "America/New_York" });
        _w.Db.Permissions.Add(new Permission { PermissionId = 900, Key = Permission, Name = "Approve" });
        _w.Db.Roles.Add(new Role { RoleId = 900, Name = "Approver", Description = "", CompanyId = CompanyId });
        _w.Db.Roles.Add(new Role { RoleId = 901, Name = "Worker", Description = "", CompanyId = CompanyId });
        _w.Db.Roles.Add(new Role { RoleId = 902, Name = "Approver", Description = "", CompanyId = OtherCompany });
        _w.Db.RolePermissions.Add(new RolePermission { RoleId = 900, PermissionId = 900 });
        _w.Db.RolePermissions.Add(new RolePermission { RoleId = 902, PermissionId = 900 });
        _w.Db.Permissions.Add(new Permission { PermissionId = 901, Key = "schedule-shift-summaries.read", Name = "Read" });
        _w.Db.RolePermissions.Add(new RolePermission { RoleId = 900, PermissionId = 901 });
        _w.Db.RolePermissions.Add(new RolePermission { RoleId = 902, PermissionId = 901 });
        _w.Db.Roles.Add(new Role { RoleId = 903, Name = "Approves without reading", Description = "", CompanyId = CompanyId });
        _w.Db.RolePermissions.Add(new RolePermission { RoleId = 903, PermissionId = 900 });
        _w.Person(5, "Ana", email: "ana@x.com");
        _w.Person(9, "Marta", email: "marta@x.com");
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        _w.Worked(9, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        Member("cu-ana", "ana@x.com", role: 900);
    }

    public void Dispose() => _w.Dispose();

    private void Member(string id, string email, int role, bool active = true, string companyId = CompanyId, string? uid = null, Guid? account = null)
    {
        _w.Db.CompanyUsers.Add(new CompanyUser { CompanyUserId = id, Uid = uid ?? "uid-" + id, Email = email, DisplayName = id, CompanyId = companyId, IsActive = active, AccountId = account });
        _w.Db.UserRoles.Add(new UserRole { CompanyUserId = id, RoleId = role, CompanyId = companyId });
    }

    private async Task<ApprovalResult> Set(ActingPerson actor, int person = 5, string status = "approved")
    {
        await _w.Db.SaveChangesAsync();
        return await new ShiftSummaryApprovalService(_w.Db, _w.Service(), _w.Clock, new OwnHoursService(_w.Db, _w.Summaries())).SetAsync(CompanyId,
            new UpdateShiftSummaryApprovalRequest { PersonId = person, Day = new DateTime(2027, 1, 5), Status = status }, actor);
    }

    /// <summary>Marta approves hours, but her role is limited to the sites given to her.</summary>
    private void MartaOnlyAt(params int[] sites)
    {
        _w.Db.Permissions.Add(new Permission { PermissionId = 902, Key = SiteScope.AllSites, Name = "All sites" });
        Member("cu-marta", "marta@x.com", role: 900);
        foreach (var site in sites)
        {
            _w.Db.UserLocationScopes.Add(new UserLocationScope { CompanyId = CompanyId, CompanyUserId = "cu-marta", LocationId = site });
        }
    }

    [Fact]
    public async Task AnApproverLimitedToOtherSites_DoesNotBlockTheDay()
    {
        MartaOnlyAt(SiteB);

        var result = await Set(Ana);

        Assert.Equal(200, result.StatusCode);
    }

    [Fact]
    public async Task AnApproverWhoHasOnlyPartOfTheDaysSites_DoesNotBlockIt()
    {
        _w.Worked(5, Utc(1, 5, 16), Utc(1, 5, 18), SiteB);
        MartaOnlyAt(SiteA);

        var result = await Set(Ana);

        Assert.Equal(200, result.StatusCode);
    }

    [Fact]
    public async Task AnApproverWhoHasTheDaysSite_StillHasToDoIt()
    {
        MartaOnlyAt(SiteA);

        var result = await Set(Ana);

        Assert.Equal("own_hours", result.Code);
    }

    [Fact]
    public async Task OwnDay_WhenSomebodyElseCanApprove_IsRefused()
    {
        Member("cu-marta", "marta@x.com", role: 900);

        var result = await Set(Ana);

        Assert.Equal((403, "own_hours"), (result.StatusCode, result.Code));
        Assert.Empty(_w.Db.ShiftSummaryApprovals);
    }

    [Theory]
    [InlineData(901, true, CompanyId)]      // Without the permission.
    [InlineData(900, false, CompanyId)]     // No longer a member.
    [InlineData(902, true, OtherCompany)]   // Approves somewhere else.
    public async Task OwnDay_WhenNobodyElseCan_IsApprovedAndSaysByTheSamePerson(int role, bool active, string companyId)
    {
        Member("cu-marta", "marta@x.com", role, active, companyId);

        Assert.True((await Set(Ana)).Ok);

        Assert.Equal(5, Assert.Single(_w.Db.ShiftSummaryApprovals).ApprovedBy);
        var row = (await _w.Summaries().GetScheduleShiftSummary(CompanyId, new DateTime(2027, 1, 5), new DateTime(2027, 1, 5), null, 5)).Single();
        Assert.True(row.ApprovedByThemselves);
    }

    [Fact]
    public async Task AWebAccountWithoutAPersonId_IsStillTheSamePersonByEmail()
    {
        Member("cu-marta", "marta@x.com", role: 900);

        Assert.Equal(403, (await Set(new ActingPerson(null, "cu-ana"))).StatusCode);
    }

    [Fact]
    public async Task ASecondLoginOfTheSamePerson_IsNotSomebodyElse()
    {
        Member("cu-ana-2", "ANA@x.com", role: 900);

        Assert.True((await Set(Ana)).Ok);
    }

    [Fact]
    public async Task SomebodyElsesDay_AndOwnDayThatIsNotAnApproval_AreNotTouched()
    {
        Member("cu-marta", "marta@x.com", role: 900);

        Assert.True((await Set(Ana, person: 9)).Ok);
        Assert.True((await Set(Ana, status: "avoid")).Ok);
        var row = (await _w.Summaries().GetScheduleShiftSummary(CompanyId, new DateTime(2027, 1, 5), new DateTime(2027, 1, 5), null, 9)).Single();
        Assert.False(row.ApprovedByThemselves);
    }

    [Fact]
    public async Task TheScreensAreTold_WhichDaysAreTheViewers()
    {
        Member("cu-marta", "marta@x.com", role: 900);
        await _w.Db.SaveChangesAsync();

        var own = await new OwnHoursService(_w.Db, _w.Summaries()).ForAsync(CompanyId, Ana);

        Assert.Equal(("another", null), (own.Approval(5), own.Approval(9)));
    }

    private void Profile(string companyUserId, int personId) =>
        _w.Db.CompanyUserProfiles.Add(new CompanyUserProfile { CompanyUserId = companyUserId, CompanyId = CompanyId, RoleId = 901, PersonId = personId });

    private async Task<OwnHours> Own(ActingPerson actor)
    {
        await _w.Db.SaveChangesAsync();
        return await new OwnHoursService(_w.Db, _w.Summaries()).ForAsync(CompanyId, actor);
    }

    [Theory]
    [InlineData("temp_0f")]   // Added to the team, never invited.
    [InlineData("invite_0f")] // Invited, never accepted.
    public async Task SomebodyWhoNeverSignedIn_CannotBeWaitedFor(string uid)
    {
        Member("cu-marta", "marta@x.com", role: 900, uid: uid);

        Assert.Equal("self", (await Own(Ana)).Approval(5));
    }

    [Fact]
    public async Task SomebodyWhoCannotReadTheHours_CannotBeWaitedFor()
    {
        Member("cu-marta", "marta@x.com", role: 903);

        Assert.Equal("self", (await Own(Ana)).Approval(5));
    }

    [Fact]
    public async Task AnAccountWhosePersonIsInactive_CannotSignIn()
    {
        var account = Guid.NewGuid();
        Member("cu-marta", "marta@x.com", role: 900, account: account);
        _w.Person(12, "Marta left", email: "left@x.com");
        _w.Db.Persons.Local.Single(p => p.PersonId == 12).AccountId = account;
        _w.Db.Persons.Local.Single(p => p.PersonId == 12).Status = "Inactive";

        Assert.Equal("self", (await Own(Ana)).Approval(5));
    }

    [Fact]
    public async Task ALoginThroughTheNewAccounts_CountsAsSomebodyElse()
    {
        Member("cu-new", "new@x.com", role: 900, uid: "account-0f", account: Guid.NewGuid());

        Assert.Equal("another", (await Own(Ana)).Approval(5));
    }

    [Fact]
    public async Task TheViewersDay_IsKnownByTheAccount()
    {
        var account = Guid.NewGuid();
        Member("cu-x", "other@x.com", role: 900, account: account);
        _w.Person(12, "By account", email: "else@x.com");
        _w.Db.Persons.Local.Single(p => p.PersonId == 12).AccountId = account;

        Assert.NotNull((await Own(new ActingPerson(null, "cu-x"))).Approval(12));
    }

    [Fact]
    public async Task TheViewersDay_IsKnownByTheProfileLink()
    {
        Member("cu-x", "other@x.com", role: 900);
        Profile("cu-x", 9);

        Assert.NotNull((await Own(new ActingPerson(null, "cu-x"))).Approval(9));
    }

    [Fact]
    public async Task ALoginWithItsOwnPerson_IsNotAlsoWhoeverHasItsEmail()
    {
        Member("cu-x", "marta@x.com", role: 900);
        Profile("cu-x", 5);

        var own = await Own(new ActingPerson(null, "cu-x"));

        Assert.Equal((true, false), (own.Approval(5) != null, own.Approval(9) != null));
    }

    [Fact]
    public async Task ASharedEmail_DoesNotMakeAnotherPersonsLoginTheViewers()
    {
        Member("cu-marta", "ana@x.com", role: 900);
        Profile("cu-marta", 9);

        Assert.Equal("another", (await Own(Ana)).Approval(5));
    }

    [Fact]
    public async Task AnEmptyEmail_MatchesNobody()
    {
        _w.Person(11, "No email", email: "");
        Member("cu-blank", "", role: 900);

        Assert.Null((await Own(new ActingPerson(null, "cu-blank"))).Approval(11));
    }

    [Fact]
    public async Task SpacesAroundTheEmail_DoNotHideTheViewersDay()
    {
        Member("cu-x", " Marta@x.com ", role: 900);

        Assert.NotNull((await Own(new ActingPerson(null, "cu-x"))).Approval(9));
    }
}
