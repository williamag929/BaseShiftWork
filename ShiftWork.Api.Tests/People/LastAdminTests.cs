using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.People;

/// <summary>A company is never left without an administrator who can sign in.</summary>
public class LastAdminTests : IDisposable
{
    private const int Admin = 700, Worker = 701;
    private readonly WorkedTimeWorld _w = new();
    private readonly Guid _account = Guid.NewGuid();

    public LastAdminTests()
    {
        _w.Db.Roles.Add(new Role { RoleId = Admin, Name = "Admin", Description = "", CompanyId = CompanyId });
        _w.Db.Roles.Add(new Role { RoleId = Worker, Name = "Worker", Description = "", CompanyId = CompanyId });
        _w.Person(5, "Ana", email: "ana@x.com");
        _w.Db.Persons.Local.Single(p => p.PersonId == 5).AccountId = _account;
        _w.Person(9, "Marta", email: "marta@x.com");
        Member("cu-ana", "ana@x.com", Admin, account: _account);
    }

    public void Dispose() => _w.Dispose();

    private void Member(string id, string email, int role, string? uid = null, bool active = true, Guid? account = null)
    {
        _w.Db.CompanyUsers.Add(new CompanyUser { CompanyUserId = id, Uid = uid ?? "uid-" + id, Email = email, DisplayName = id, CompanyId = CompanyId, IsActive = active, AccountId = account });
        _w.Db.UserRoles.Add(new UserRole { CompanyUserId = id, RoleId = role, CompanyId = CompanyId });
    }

    private CompanyUserService Users => new(_w.Db);
    private UserRoleService UserRoles => new(_w.Db, new Mock<IAuditLogService>().Object);
    private PeopleService Staff => new(_w.Db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object);
    private RoleService Roles => new(_w.Db, NullLogger<RoleService>.Instance);

    private async Task<Person> Changed(int id, Action<Person> change)
    {
        var person = _w.Db.Persons.Single(p => p.PersonId == id);
        change(person);
        return await Staff.Update(person);
    }

    /// <summary>Every way of leaving the company without Ana.</summary>
    public static TheoryData<string> Ways => new() { "deactivate", "delete-user", "take-role", "person-inactive", "person-status", "delete-person", "rename-role" };

    private Task Try(string way) => way switch
    {
        "deactivate" => Users.SetActiveAsync("cu-ana", false),
        "delete-user" => Users.DeleteAsync("cu-ana"),
        "take-role" => UserRoles.UpdateUserRolesAsync(CompanyId, "uid-cu-ana", new[] { Worker }),
        "person-inactive" => Changed(5, p => p.Status = "Inactive"),
        "person-status" => Staff.UpdatePersonStatus(5, "Inactive"),
        "delete-person" => Staff.Delete(CompanyId, 5),
        _ => Roles.Update(Renamed()),
    };

    private Role Renamed()
    {
        _w.Db.ChangeTracker.Clear();
        return new Role { RoleId = Admin, Name = "Boss", Description = "", CompanyId = CompanyId };
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task TheLastAdmin_Stays(string way)
    {
        // None of these can sign in today, so none of them counts.
        Member("cu-added", "added@x.com", Admin, uid: "temp_1");
        Member("cu-invited", "invited@x.com", Admin, uid: "invite_1");
        Member("cu-gone", "gone@x.com", Admin, active: false);
        await _w.Db.SaveChangesAsync();

        await Assert.ThrowsAsync<LastAdminException>(() => Try(way));

        using var after = _w.NewContext();
        Assert.True(after.CompanyUsers.Single(u => u.CompanyUserId == "cu-ana").IsActive);
        Assert.Equal(Admin, after.UserRoles.Single(r => r.CompanyUserId == "cu-ana").RoleId);
        Assert.Equal("Active", after.Persons.Single(p => p.PersonId == 5).Status);
        Assert.Equal("Admin", after.Roles.Single(r => r.RoleId == Admin).Name);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task WithAnotherAdminWhoCanSignIn_ItIsAllowed(string way)
    {
        if (way == "rename-role") return; // The name is the role: renaming it takes it from everybody.
        Member("cu-marta", "marta@x.com", Admin);
        await _w.Db.SaveChangesAsync();

        await Try(way);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingAUser_TakesTheirRolesWithThem(bool rolesAlreadyLoaded)
    {
        Member("cu-marta", "marta@x.com", Worker);
        await _w.Db.SaveChangesAsync();
        if (!rolesAlreadyLoaded) _w.Db.ChangeTracker.Clear();

        Assert.True(await Users.DeleteAsync("cu-marta"));

        using var after = _w.NewContext();
        Assert.Empty(after.UserRoles.Where(r => r.CompanyUserId == "cu-marta"));
        Assert.DoesNotContain(after.CompanyUsers, u => u.CompanyUserId == "cu-marta");
    }

    [Fact]
    public async Task SomebodyElse_CanAlwaysBeChanged()
    {
        Member("cu-marta", "marta@x.com", Worker);
        await _w.Db.SaveChangesAsync();

        await Users.SetActiveAsync("cu-marta", false);
        await Changed(9, p => p.Status = "Inactive");
        await Staff.Delete(CompanyId, 9);
        await UserRoles.UpdateUserRolesAsync(CompanyId, "uid-cu-ana", new[] { Admin, Worker });
    }
}
