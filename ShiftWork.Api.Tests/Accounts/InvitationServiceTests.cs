using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

public class InvitationServiceTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    private IInvitationService Sut => _w.Get<IInvitationService>();

    public InvitationServiceTests()
    {
        _w.User("boss", "A", "boss@x.com", Admin);
        _w.User("sam", "A", "sam@x.com", Supervisor);
        _w.User("bb", "B", "bb@x.com", EmployeeB);
        _w.Person(7, "A", "ana@x.com");
    }

    public void Dispose() => _w.Dispose();

    private Task<AccountResult> Invite(int person = 7, string by = "sam", params int[] roles) => Sut.InviteAsync("A", Firebase($"uid-{by}"), person, roles);
    private string Token => _w.Mail.Last("invite").Token;
    private Task<AccountResult> Accept(string token, string password = Password) => Sut.AcceptAsync(new AcceptInvitationRequest(token, password), null);
    private static string? Code(AccountResult r) => (r.Body as AccountError)?.Code;

    [Fact]
    public async Task Accept_New_CreatesAVerifiedAccount_WithTheRole()
    {
        Assert.Equal(new AccountResult(204), await Invite(roles: Employee));
        var info = (InvitationDto)(await Sut.GetAsync(Token)).Body!;
        Assert.Equal(new InvitationDto("Techos Peña", "P7", "ana@x.com", false), info);

        Assert.IsType<SessionTokens>((await Accept(Token)).Body);
        var account = _w.Db.Users.Single();
        Assert.True(account.EmailConfirmed);
        Assert.Equal(account.Id, _w.Db.Persons.Single(p => p.PersonId == 7).AccountId);
        var user = await _w.In("A", account.Id);
        Assert.Equal("7", user.FindFirstValue("personId"));
        var me = (MeDto)(await _w.Accounts.MeAsync(account.Id)).Body!;
        Assert.Equal("Employee", me.Companies.Single().Roles.Single());
        Assert.Equal(404, (await Accept(Token)).Status);
    }

    [Fact]
    public async Task Accept_ExistingAccount_NeedsItsPassword_AndJoinsTheSecondCompany()
    {
        var ana = _w.Account("ana@x.com").Id;
        _w.Person(20, "B", "ana@x.com", account: ana);
        await Invite(roles: Employee);
        Assert.True(((InvitationDto)(await Sut.GetAsync(Token)).Body!).HasAccount);
        Assert.Equal(401, (await Accept(Token, "wrong-password")).Status);
        Assert.Null(_w.Db.Persons.AsNoTracking().Single(p => p.PersonId == 7).AccountId);
        Assert.IsType<SessionTokens>((await Accept(Token)).Body);
        Assert.Equal(2, ((MeDto)(await _w.Accounts.MeAsync(ana)).Body!).Companies.Count);
    }

    [Fact]
    public async Task Accept_TheOlderLogin_IsKept_AndLinked()
    {
        var old = _w.User("ana", "A", "Ana@x.com", Employee, person: 7);
        await Invite(roles: Employee);
        await Accept(Token);
        Assert.Equal(("uid-ana", _w.Db.Users.Single().Id), (old.Uid, old.AccountId));
        Assert.Equal(1, _w.Db.UserRoles.Count(r => r.CompanyUserId == "ana"));
    }

    [Fact]
    public async Task Accept_TooLate_Cancelled_OrForAnotherEmail_Is404()
    {
        await Invite();
        var first = Token;
        await Invite();
        Assert.Equal(404, (await Accept(first)).Status);

        Assert.Equal(204, (await Sut.CancelAsync("A", 7)).Status);
        Assert.Equal(404, (await Accept(Token)).Status);
        Assert.Equal(404, (await Sut.CancelAsync("A", 7)).Status);

        await Invite();
        _w.Db.Persons.Single(p => p.PersonId == 7).Email = "other@x.com";
        await _w.Db.SaveChangesAsync();
        Assert.Equal(404, (await Accept(Token)).Status);

        await Invite();
        _w.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(404, (await Accept(Token)).Status);
        Assert.Empty(_w.Db.Users);
    }

    [Fact]
    public async Task Invite_MoreAccessThanTheInviters_Is403()
    {
        Assert.Equal("more_access_than_yours", Code(await Invite(roles: Admin)));
        Assert.Equal("more_access_than_yours", Code(await Invite(roles: EmployeeB)));
        _w.Person(8, "A", "boss@x.com");
        Assert.Equal("more_access_than_yours", Code(await Invite(person: 8)));
        Assert.Equal(204, (await Invite(person: 8, by: "boss")).Status);
        Assert.Equal(404, (await Sut.InviteAsync("A", Firebase("uid-sam"), 999, null)).Status);
        Assert.Equal(404, (await Sut.InviteAsync("B", Firebase("uid-bb"), 7, null)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Accept_AfterTheInviterLostTheirRights_GivesNoRole(bool blocked)
    {
        await Invite(by: "boss", roles: Supervisor);
        if (blocked) _w.Db.CompanyUsers.Single(u => u.CompanyUserId == "boss").IsActive = false;
        else _w.Db.UserRoles.Remove(_w.Db.UserRoles.Single(r => r.CompanyUserId == "boss"));
        await _w.Db.SaveChangesAsync();
        Assert.Equal(200, (await Accept(Token)).Status);
        Assert.Empty(((MeDto)(await _w.Accounts.MeAsync(_w.Db.Users.Single().Id)).Body!).Companies.Single().Roles);
    }

    [Fact]
    public async Task Accept_ARoleWaitingFromTheOlderFlow_IsCheckedToo()
    {
        var old = _w.User("ana", "A", "ana@x.com", Employee, person: 7);
        _w.Db.CompanyUserProfiles.Add(new ShiftWork.Api.Models.CompanyUserProfile { CompanyUserId = "ana", CompanyId = "A", RoleId = Admin, PersonId = 7, IsActive = true });
        await _w.Db.SaveChangesAsync();
        await Invite(by: "boss");
        _w.Db.CompanyUsers.Single(u => u.CompanyUserId == "boss").IsActive = false;
        await _w.Db.SaveChangesAsync();
        await Accept(Token);
        Assert.Equal(Employee, _w.Db.UserRoles.Single(r => r.CompanyUserId == old.CompanyUserId).RoleId);
    }

    [Fact]
    public async Task Send_ToSomeoneWithAnAccount_GoesToTheAccountsMailbox()
    {
        await Invite(roles: Employee);
        await Accept(Token);
        _w.Db.Persons.Single(p => p.PersonId == 7).Email = "manager-wrote-this@x.com";
        await _w.Db.SaveChangesAsync();

        var (result, isReset) = await Sut.SendAsync("A", Firebase("uid-sam"), 7, null);
        Assert.Equal((204, true), (result.Status, isReset));
        Assert.Equal("ana@x.com", _w.Mail.Last("reset").To);
    }

    [Fact]
    public async Task Send_AResetForSomeoneWithMoreAccess_Is403()
    {
        var boss = _w.Account("boss@x.com");
        _w.Person(8, "A", "boss@x.com", account: boss.Id);
        _w.Db.CompanyUsers.Single(u => u.CompanyUserId == "boss").AccountId = boss.Id;
        await _w.Db.SaveChangesAsync();
        Assert.Equal(403, (await Sut.SendAsync("A", Firebase("uid-sam"), 8, null)).Result.Status);
        Assert.Equal(0, _w.Mail.Count("reset"));
    }

    [Fact]
    public async Task Accept_SetsTheOlderPhonePassword_OfThisEmployeeOnly()
    {
        var ana = _w.Account("ana@x.com").Id;
        _w.Person(20, "B", "ana@x.com", "phone-in-b", ana);
        await Invite();
        await Accept(Token);
        Assert.True(BCrypt.Net.BCrypt.Verify(Password, _w.Db.Persons.Single(p => p.PersonId == 7).PasswordHash));
        Assert.True(BCrypt.Net.BCrypt.Verify("phone-in-b", _w.Db.Persons.Single(p => p.PersonId == 20).PasswordHash));
    }

    [Fact]
    public async Task Invite_SomeoneWithAccess_OrWithoutEmail_IsRefused()
    {
        await Invite();
        await Accept(Token);
        Assert.Equal("already_has_access", Code(await Invite()));
        _w.Person(9, "A", "");
        Assert.Equal("email_missing", Code(await Invite(person: 9)));
    }

    [Fact]
    public async Task TwoEmployeesWithOneEmail_CannotShareTheAccount()
    {
        _w.Person(8, "A", "ana@x.com");
        await Invite();
        await Accept(Token);
        await Invite(person: 8);
        Assert.Equal("already_in_company", Code(await Accept(Token)));
    }
}
