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
        _w.Person(5, "Ana", email: "ana@x.com");
        _w.Person(9, "Marta", email: "marta@x.com");
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        _w.Worked(9, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        Member("cu-ana", "ana@x.com", role: 900);
    }

    public void Dispose() => _w.Dispose();

    private void Member(string id, string email, int role, bool active = true, string companyId = CompanyId)
    {
        _w.Db.CompanyUsers.Add(new CompanyUser { CompanyUserId = id, Uid = "uid-" + id, Email = email, DisplayName = id, CompanyId = companyId, IsActive = active });
        _w.Db.UserRoles.Add(new UserRole { CompanyUserId = id, RoleId = role, CompanyId = companyId });
    }

    private async Task<ApprovalResult> Set(ActingPerson actor, int person = 5, string status = "approved")
    {
        await _w.Db.SaveChangesAsync();
        return await new ShiftSummaryApprovalService(_w.Db, _w.Service(), _w.Clock, new OwnHoursService(_w.Db)).SetAsync(CompanyId,
            new UpdateShiftSummaryApprovalRequest { PersonId = person, Day = new DateTime(2027, 1, 5), Status = status }, actor);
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

        var own = await new OwnHoursService(_w.Db).ForAsync(CompanyId, Ana);

        Assert.Equal(("another", null), (own.Approval(5), own.Approval(9)));
    }
}
