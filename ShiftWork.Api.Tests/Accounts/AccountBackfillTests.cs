using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

public class AccountBackfillTests : IDisposable
{
    private const string Old = "old-phone-1";
    private readonly AccountsWorld _w = new();
    public void Dispose() => _w.Dispose();

    private Task<BackfillReport> Run(bool write = true) => _w.Get<AccountBackfill>().RunAsync(write);
    private Account? Find(string email) => _w.Db.Users.AsNoTracking().SingleOrDefault(a => a.NormalizedEmail == email.ToUpper());
    private Guid? OfPerson(int id) => _w.Db.Persons.AsNoTracking().Single(p => p.PersonId == id).AccountId;
    private Guid? OfUser(string id) => _w.Db.CompanyUsers.AsNoTracking().Single(u => u.CompanyUserId == id).AccountId;

    [Fact]
    public async Task OnePerson_KeepsThePassword()
    {
        _w.Person(1, "A", "Ana@x.com", Old);
        var report = await Run();
        Assert.Equal((1, 0), (report.KeepPassword, report.CreatePassword));
        Assert.Equal(Find("ana@x.com")!.Id, OfPerson(1));
        await _w.SignIn("ana@x.com", Old);
    }

    [Fact]
    public async Task PersonAndUserJoined_KeepThePassword()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        _w.User("a", "A", "ana@x.com", Admin, person: 1);
        await Run();
        var id = Find("ana@x.com")!.Id;
        Assert.Equal(((Guid?)id, (Guid?)id), (OfPerson(1), OfUser("a")));
        await _w.SignIn("ana@x.com", Old);
    }

    [Fact]
    public async Task UserWithoutPerson_MustCreateAPassword()
    {
        _w.User("a", "A", "ana@x.com", Admin);
        await Run();
        Assert.Equal(Find("ana@x.com")!.Id, OfUser("a"));
        Assert.True(Find("ana@x.com")!.MustResetPassword);
    }

    [Fact]
    public async Task PersonAndUserNotJoined_LinksOnlyTheUser_AndIsListed()
    {
        // Someone who can edit employees could have typed the Admin's email on a person whose password they know.
        _w.Person(1, "A", "boss@x.com", Old);
        _w.User("boss", "A", "boss@x.com", Admin);
        var report = await Run();
        Assert.Null(OfPerson(1));
        Assert.Equal(Find("boss@x.com")!.Id, OfUser("boss"));
        Assert.Null(Find("boss@x.com")!.PasswordHash);
        Assert.Equal(1, report.Review.Single().PersonIds.Single());
    }

    [Fact]
    public async Task TwoPeopleWithOneEmail_AreOnlyListed()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        _w.Person(2, "A", "ANA@x.com", Old);
        var report = await Run();
        Assert.Null(Find("ana@x.com"));
        Assert.Equal(new[] { 1, 2 }, report.Review.Single().PersonIds);
    }

    [Fact]
    public async Task SeveralCompanies_AreJoined_OnlyByTheMailbox()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        _w.User("a", "A", "ana@x.com", Admin, person: 1);
        _w.Person(2, "B", "ana@x.com", "known-by-b");
        await Run();
        var account = Find("ana@x.com")!;
        Assert.Equal((account.Id, account.Id), (OfPerson(1)!.Value, OfPerson(2)!.Value));
        Assert.True(account.MustResetPassword);
        Assert.Null(account.PasswordHash);
    }

    [Fact]
    public async Task KioskOnly_Inactive_Example_AndPending_GetNoAccount()
    {
        _w.Person(1, "A", "kiosk@x.com");
        _w.Person(2, "A", "gone@x.com", Old, status: "Inactive");
        _w.Person(3, "A", "sample@x.com", Old).IsSandbox = true;
        _w.User("p", "A", "pending@x.com", Employee).Uid = "invite_abc";
        await _w.Db.SaveChangesAsync();
        Assert.Equal(1, (await Run()).WithoutAccess);
        Assert.Empty(_w.Db.Users);
    }

    [Fact]
    public async Task Preview_WritesNothing_AndCreateTwice_AddsNothing()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        Assert.Equal(1, (await Run(write: false)).KeepPassword);
        Assert.Empty(_w.Db.Users);
        await Run();
        var again = await Run();
        Assert.Equal((0, 0, 0), (again.KeepPassword, again.CreatePassword, again.Completed));
        Assert.Single(_w.Db.Users);
    }

    [Fact]
    public async Task ACompanyAddedLater_NeedsAnInvitation()
    {
        // The first company may have written somebody else's email on an employee whose password it knows.
        _w.Person(1, "A", "ana@x.com", Old);
        await Run();
        _w.Db.Users.Single().EmailConfirmed = true;
        _w.User("b", "B", "ana@x.com", EmployeeB);
        Assert.Equal("already has an account: send an invitation", (await Run()).Review.Single().Reason);
        Assert.Null(OfUser("b"));
    }

    [Fact]
    public async Task TheOtherHalfInTheSameCompany_IsCompleted()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        await Run();
        _w.User("a", "A", "ana@x.com", Employee, person: 1);
        Assert.Equal(1, (await Run()).Completed);
        Assert.Equal(OfPerson(1), OfUser("a"));
        await _w.SignIn("ana@x.com", Old);
    }

    [Fact]
    public async Task Output_ShortensEmails()
    {
        _w.Person(1, "A", "ana.lopez@x.com", Old);
        _w.Person(2, "A", "ana.lopez@x.com", Old);
        var output = new StringWriter();
        await AccountBackfill.PrintAsync(await Run(write: false), false, output);
        Assert.Contains("a***@x.com", output.ToString());
        Assert.DoesNotContain("lopez", output.ToString());
    }

    // ── The older routes while both logins live ──

    private AuthController Auth(ClaimsPrincipal? user = null) => new(_w.Db, new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper(), NullLogger<AuthController>.Instance,
        new ConfigurationBuilder().Build(), new Mock<INotificationService>().Object, _w.Get<ICompanyRegistrationService>(), _w.Sessions)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user ?? new ClaimsPrincipal(), RequestServices = new ServiceCollection().AddSingleton(new LoginAttempts(_w.Cache)).BuildServiceProvider() } },
    };

    private async Task<JwtSecurityToken?> OldLogin(string password)
    {
        var body = (await Auth().Login(new ApiLoginRequest("ana@x.com", password)) as OkObjectResult)?.Value;
        return body == null ? null : new JwtSecurityTokenHandler().ReadJwtToken((string)body.GetType().GetProperty("token")!.GetValue(body)!);
    }

    [Fact]
    public async Task OldLogin_WorksBeforeAndAfter_AndThenItsSessionCanBeEnded()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        Assert.DoesNotContain((await OldLogin(Old))!.Claims, c => c.Type == "sid");
        await Run();
        var token = (await OldLogin(Old))!;
        Assert.Equal((ApiToken.Issuer, "1", "A"), (token.Issuer, token.Claims.Single(c => c.Type == "personId").Value, token.Claims.Single(c => c.Type == "companyId").Value));
        var sid = Guid.Parse(token.Claims.Single(c => c.Type == "sid").Value);
        Assert.True(await _w.Sessions.IsOpenAsync(sid));
        await _w.Sessions.EndAllAsync(OfPerson(1)!.Value, "test");
        Assert.False(await _w.Sessions.IsOpenAsync(sid));
        Assert.Null(await OldLogin("wrong-password"));
    }

    private static ClaimsPrincipal Phone(string company, int person) => new(new ClaimsIdentity(new[] { new Claim("iss", ApiToken.Issuer), new Claim("companyId", company), new Claim("personId", person.ToString()) }, "t"));

    [Fact]
    public async Task ACompany_CannotSetThePasswordOfAnAccount_ThroughTheOlderRoutes()
    {
        // B writes the email of A's Admin on its own employee, waits for the accounts, and invites that employee.
        _w.Person(1, "A", "boss@x.com", Old);
        _w.User("boss", "A", "boss@x.com", Admin, person: 1);
        var planted = _w.Person(2, "B", "boss@x.com", "known-by-b");
        await Run();
        planted.Email = "evil@b.com";
        var invited = _w.User("evil", "B", "evil@b.com", EmployeeB, person: 2);
        invited.Uid = InviteToken.Prefix + Guid.NewGuid().ToString("N");
        invited.CreatedAt = invited.UpdatedAt = DateTime.UtcNow;
        await _w.Db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await Auth().AcceptInvite(new AcceptInviteRequest(invited.Uid, "B", 2, "evil@b.com", "chosen-by-evil")));
        Assert.IsType<OkObjectResult>(await Auth(Phone("B", 2)).SetPassword(new SetPasswordRequest(2, "chosen-by-evil")));

        Assert.Null(Find("boss@x.com")!.PasswordHash);
        Assert.Equal(401, (await _w.Accounts.SignInAsync(new ShiftWork.Api.DTOs.SignInRequest("boss@x.com", "chosen-by-evil"), null)).Status);
    }

    [Fact]
    public async Task ANewPassword_ReachesTheOldPhones()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        await Run();
        await _w.Accounts.ForgotPasswordAsync("ana@x.com");
        await _w.Accounts.ResetPasswordAsync(_w.Mail.Last("reset").Token, Password);
        Assert.NotNull(await OldLogin(Password));
        Assert.Null(await OldLogin(Old));
    }

    [Fact]
    public async Task SeveralCompanies_KeepTheOldLogin()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        _w.Person(2, "B", "ana@x.com", "other-phone");
        await Run();
        Assert.Equal("B", (await OldLogin("other-phone"))!.Claims.Single(c => c.Type == "companyId").Value);
    }

    [Fact]
    public async Task AnAccountSession_CannotUseTheOlderSetPassword()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        await Run();
        var result = await Auth(await _w.In(null, OfPerson(1)!.Value)).SetPassword(new SetPasswordRequest(1, "chosen-in-app"));
        Assert.Equal(403, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task OlderRoutes_CannotSkipTheSecondStep()
    {
        _w.Person(1, "A", "ana@x.com", Old);
        await Run();
        _w.Db.Users.Single().TwoFactorEnabled = true;
        var invited = _w.User("a", "A", "ana@x.com", Employee, person: 1);
        invited.Uid = InviteToken.Prefix + Guid.NewGuid().ToString("N");
        invited.CreatedAt = invited.UpdatedAt = DateTime.UtcNow;
        await _w.Db.SaveChangesAsync();
        Assert.Null(await OldLogin(Old));
        Assert.IsType<UnauthorizedObjectResult>(await Auth().AcceptInvite(new AcceptInviteRequest(invited.Uid, "A", 1, "ana@x.com", "chosen-in-app")));
    }
}
