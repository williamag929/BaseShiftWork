using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.People;

public class AccountRecoveryTests : IDisposable
{
    private const int Admin = 1, Supervisor = 2, Employee = 3, OtherCompany = 4;
    private const int Boss = 10, Sam = 11, Ana = 12;

    private readonly ShiftWorkContext _db = new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);
    private readonly IMapper _mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();
    private readonly Mock<INotificationService> _email = new();
    private readonly FakeAccountEmails _emails = new();
    private readonly RoleGrantRule _rule;
    private readonly InvitationService _invitations;

    public AccountRecoveryTests()
    {
        _db.Permissions.AddRange(new Permission { PermissionId = 1, Key = "people.read", Name = "r" }, new Permission { PermissionId = 2, Key = "people.update", Name = "u" }, new Permission { PermissionId = 3, Key = "roles.update", Name = "a" });
        _db.Roles.AddRange(
            new Role { RoleId = Admin, CompanyId = "A", Name = "Admin", Description = "" }, new Role { RoleId = Supervisor, CompanyId = "A", Name = "Supervisor", Description = "" },
            new Role { RoleId = Employee, CompanyId = "A", Name = "Employee", Description = "" }, new Role { RoleId = OtherCompany, CompanyId = "B", Name = "Employee", Description = "" });
        foreach (var (role, keys) in new[] { (Admin, new[] { 1, 2, 3 }), (Supervisor, new[] { 1, 2 }), (Employee, new[] { 1 }), (OtherCompany, new[] { 1 }) })
            _db.RolePermissions.AddRange(keys.Select(k => new RolePermission { RoleId = role, PermissionId = k }));

        _db.Persons.AddRange(
            new Person { PersonId = Boss, CompanyId = "A", Name = "Boss", Email = "boss@x.com", PasswordHash = "boss-hash" },
            new Person { PersonId = Sam, CompanyId = "A", Name = "Sam", Email = "sam@x.com", PasswordHash = "sam-hash" },
            new Person { PersonId = Ana, CompanyId = "A", Name = "<b>Ana</b>", Email = "ana@x.com" });
        Login("cu-boss", "uid-boss", "boss@x.com", "A", Admin);
        Login("cu-sam", "uid-sam", "sam@x.com", "A", Supervisor);
        Login("cu-b", "uid-b", "b@x.com", "B", OtherCompany);
        _db.SaveChanges();

        _rule = new RoleGrantRule(_db, new UserRoleService(_db, new Mock<IAuditLogService>().Object));
        _invitations = new InvitationService(_db, TimeProvider.System, _rule, new ActingPersonService(_db), new Mock<IAccountService>().Object, _emails);
    }

    public void Dispose() => _db.Dispose();

    private void Login(string id, string uid, string email, string companyId, int role)
    {
        _db.CompanyUsers.Add(new CompanyUser { CompanyUserId = id, Uid = uid, Email = email, DisplayName = email, CompanyId = companyId });
        _db.UserRoles.Add(new UserRole { CompanyUserId = id, RoleId = role, CompanyId = companyId });
    }

    private static ControllerContext As(string uid) => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, uid), new Claim("user_id", uid) }, "test")) },
    };

    private PeopleController People(string uid) => new(
        new PeopleService(_db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object), new Mock<IShiftEventService>().Object,
        new CompanyUserService(_db), new CompanyUserProfileService(_db, NullLogger<CompanyUserProfileService>.Instance), _mapper,
        new MemoryCache(new MemoryCacheOptions()), NullLogger<PeopleController>.Instance, new Mock<IWebhookService>().Object,
        new Mock<IAuditLogService>().Object, _db, _rule, _invitations)
    { ControllerContext = As(uid) };

    private CompanyUsersController Users(string uid) => new(new CompanyUserService(_db), new UserRoleService(_db, new Mock<IAuditLogService>().Object),
        new Mock<ICompanyUserProfileService>().Object, NullLogger<CompanyUsersController>.Instance, _mapper)
    { ControllerContext = As(uid) };

    private AuthController Auth() => new(_db, _mapper, NullLogger<AuthController>.Instance,
        new ConfigurationBuilder().Build(), _email.Object, new Mock<ICompanyRegistrationService>().Object, new Mock<IAccountSessionService>().Object);

    private static int? Code<T>(ActionResult<T> result) => (result.Result as ObjectResult)?.StatusCode;
    private static PersonDto Dto(Person p, string email) => new() { PersonId = p.PersonId, CompanyId = "A", Name = p.Name, Email = email, Password = "chosen-by-other" };
    private Person Row(int id) => _db.Persons.AsNoTracking().Single(p => p.PersonId == id);
    private Task<ActionResult<SendInviteResponse>> Invite(string asUid, int person, params int[] roles) =>
        People(asUid).SendInvite("A", person, new SendInviteRequest { RoleIds = roles.ToList(), InviteUrl = "https://evil.test/x" });

    [Fact]
    public async Task Invite_AnswerHasNoTokenOrLink()
    {
        var answer = Assert.IsType<SendInviteResponse>(Assert.IsType<OkObjectResult>((await Invite("uid-sam", Ana, Employee)).Result).Value);
        Assert.DoesNotContain(_emails.Last("invite").Token, System.Text.Json.JsonSerializer.Serialize(answer));
    }

    [Fact]
    public async Task Invite_LinkIsOurs_AndNobodyGetsInBeforeAccepting()
    {
        await Invite("uid-sam", Ana, Employee);
        Assert.StartsWith("https://app.loqzen.com/auth/invitation?token=", _emails.Last("invite").Link);
        Assert.Equal(Employee.ToString(), _db.Invitations.Single().RoleIds);
        Assert.DoesNotContain(_db.CompanyUsers, u => u.Email == "ana@x.com");
    }

    [Theory]
    [InlineData(Admin)]
    [InlineData(OtherCompany)]
    [InlineData(999)]
    public async Task Invite_WithARoleTheInviterCannotGive_Is403(int role)
    {
        Assert.Equal(403, Code(await Invite("uid-sam", Ana, Employee, role)));
        Assert.DoesNotContain(_db.CompanyUsers, u => u.Email == "ana@x.com");
        Assert.Empty(_emails.Sent);
    }

    [Theory]
    [InlineData("boss@x.com")]
    [InlineData("BOSS@x.com")]
    public async Task ResetForSomeoneWithMoreRights_Is403(string email)
    {
        _db.Persons.Single(p => p.PersonId == Boss).Email = email;
        await _db.SaveChangesAsync();
        Assert.Equal(403, Code(await Invite("uid-sam", Boss)));
        Assert.Equal("uid-boss", _db.CompanyUsers.Single(u => u.CompanyUserId == "cu-boss").Uid);
        Assert.Equal("boss-hash", Row(Boss).PasswordHash);
    }

    [Fact]
    public async Task Admin_CanResetASupervisor() => Assert.IsType<OkObjectResult>((await Invite("uid-boss", Sam)).Result);

    [Fact]
    public async Task InviteStatus_IsPending_UntilItIsAccepted()
    {
        await Invite("uid-sam", Ana, Employee);
        var status = Assert.IsType<InviteStatusResponse>(Assert.IsType<OkObjectResult>((await People("uid-sam").GetInviteStatus("A", Ana)).Result).Value);
        Assert.Equal("Pending", status.Status);
    }

    private void OlderInvitation(string token)
    {
        _db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-ana", Uid = token, Email = "ana@x.com", DisplayName = "Ana", CompanyId = "A", UpdatedAt = DateTime.UtcNow });
        _db.SaveChanges();
    }

    [Fact]
    public async Task PendingToken_IsHiddenWhereUsersAreListed()
    {
        OlderInvitation("invite_secret");
        var status = Assert.IsType<InviteStatusResponse>(Assert.IsType<OkObjectResult>((await People("uid-sam").GetInviteStatus("A", Ana)).Result).Value);
        Assert.Equal(("Pending", "invite_pending"), (status.Status, status.CompanyUser!.Uid));
        var all = Assert.IsAssignableFrom<IEnumerable<CompanyUserDto>>(Assert.IsType<OkObjectResult>((await Users("uid-sam").GetCompanyUsers("A")).Result).Value);
        Assert.Equal(new[] { "invite_pending", "uid-boss", "uid-sam" }, all.Select(u => u.Uid).Order());
    }

    [Fact]
    public async Task Accept_ForAnotherEmployee_IsRefused()
    {
        const string token = "invite_secret";
        OlderInvitation(token);
        Assert.IsType<BadRequestObjectResult>(await Auth().AcceptInvite(new AcceptInviteRequest(token, "A", Boss, "ana@x.com", "stolen-password")));
        Assert.Equal("boss-hash", Row(Boss).PasswordHash);
        Assert.IsType<OkObjectResult>(await Auth().AcceptInvite(new AcceptInviteRequest(token, "A", Ana, "ana@x.com", "my-own-password")));
    }

    [Theory]
    [InlineData(Admin, new[] { Admin, Employee })] // never taken away by an invitation
    [InlineData(Supervisor, new[] { Employee })]
    public async Task Accept_GivesTheRolesOfTheInvitation_WithoutTakingAdminAway(int held, int[] after)
    {
        const string token = "invite_secret";
        OlderInvitation(token);
        _db.UserRoles.Add(new UserRole { CompanyUserId = "cu-ana", RoleId = held, CompanyId = "A" });
        _db.CompanyUserProfiles.Add(new CompanyUserProfile { CompanyUserId = "cu-ana", CompanyId = "A", RoleId = Employee, PersonId = Ana, IsActive = true });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        Assert.IsType<OkObjectResult>(await Auth().AcceptInvite(new AcceptInviteRequest(token, "A", Ana, "ana@x.com", "my-own-password")));

        Assert.Equal(after, _db.UserRoles.AsNoTracking().Where(r => r.CompanyUserId == "cu-ana").Select(r => r.RoleId).OrderBy(r => r).ToArray());
    }

    [Fact]
    public async Task EditingOrCreatingAnEmployee_IgnoresThePassword()
    {
        Assert.IsType<OkObjectResult>(await People("uid-boss").PutPerson("A", Sam, Dto(Row(Sam), "sam@x.com")));
        Assert.Equal("sam-hash", Row(Sam).PasswordHash);
        await People("uid-boss").PostPerson("A", new PersonDto { CompanyId = "A", Name = "New", Email = "new@x.com", Status = "Active", Password = "chosen-by-other" });
        Assert.Null(_db.Persons.Single(p => p.Email == "new@x.com").PasswordHash);
    }

    [Theory]
    [InlineData(Sam, "Boss@x.com")]
    [InlineData(Boss, "sam2@x.com")]
    public async Task Email_OfSomeoneWithMoreRights_CannotBeTakenOrReplaced(int person, string email)
    {
        var before = Row(person).Email;
        Assert.Equal(403, Assert.IsType<ObjectResult>(await People("uid-sam").PutPerson("A", person, Dto(Row(person), email))).StatusCode);
        Assert.Equal(before, Row(person).Email);
    }

    [Theory]
    [InlineData("uid-sam", Ana, "ana2@x.com")]
    [InlineData("uid-sam", Boss, "boss@x.com")]
    [InlineData("uid-boss", Sam, "boss@x.com")]
    public async Task OrdinaryEdits_StillWork(string asUid, int person, string email)
    {
        Assert.IsType<OkObjectResult>(await People(asUid).PutPerson("A", person, Dto(Row(person), email)));
        Assert.Equal(email, Row(person).Email);
    }

    [Fact]
    public async Task OlderRoutes_CannotGiveMoreRightsEither()
    {
        var roles = new List<int> { Admin };
        Assert.Equal(403, Code(await People("uid-sam").LinkUserToPerson("A", Ana, new LinkUserToPersonRequest { RoleIds = roles })));
        Assert.Equal(403, Code(await People("uid-sam").CreateEmployeeWithUser("A", new CreateEmployeeWithUserRequest { Name = "N", Email = "n@x.com", RoleIds = roles, CreateUserAccount = true })));
        Assert.Equal(403, Code(await People("uid-sam").RegisterUser("A", new RegisterUserRequest { Name = "N", Email = "n@x.com", RoleIds = roles })));
        Assert.Equal(3, _db.Persons.Count());
        Assert.Empty(_db.CompanyUserProfiles);
    }

    [Fact]
    public async Task UsersOfAnotherCompany_AreNotFound()
    {
        var users = Users("uid-boss");
        Assert.IsType<NotFoundObjectResult>((await users.GetCompanyUser("A", "cu-b")).Result);
        Assert.IsType<NotFoundObjectResult>((await users.SetCompanyUserActive("A", "cu-b", new SetActiveDto { IsActive = false })).Result);
        Assert.IsType<NotFoundObjectResult>(await users.DeleteCompanyUser("A", "cu-b"));
        Assert.IsType<NotFoundObjectResult>(await users.UpdateCompanyUser("A", "cu-b", new CompanyUserDto { Uid = "cu-b", Email = "me@x.com", DisplayName = "x" }, _rule));
        var other = _db.CompanyUsers.AsNoTracking().Single(u => u.CompanyUserId == "cu-b");
        Assert.Equal((true, "b@x.com"), (other.IsActive, other.Email));
    }

    [Fact]
    public async Task LoginOfSomeoneWithMoreRights_CannotBeEdited()
    {
        var edit = new CompanyUserDto { Uid = "cu-boss", Email = "sam@x.com", DisplayName = "x" };
        Assert.Equal(403, Assert.IsType<ObjectResult>(await Users("uid-sam").UpdateCompanyUser("A", "cu-boss", edit, _rule)).StatusCode);
    }

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Development", true)]
    public async Task EmailBody_IsLoggedOnlyInDevelopment(string environment, bool logged)
    {
        var log = new Mock<ILogger<NotificationService>>();
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == environment);
        await new NotificationService(new ConfigurationBuilder().Build(), log.Object, null, env).SendEmailAsync("ana@x.com", "Hi", "secret-link");
        var lines = string.Join("\n", log.Invocations.Where(i => i.Method.Name == "Log").Select(i => i.Arguments[2].ToString()));
        Assert.Contains("ana@x.com", lines);
        Assert.Equal(logged, lines.Contains("secret-link"));
    }
}
