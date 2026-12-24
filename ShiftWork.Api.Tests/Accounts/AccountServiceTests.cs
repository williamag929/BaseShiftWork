using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

public class AccountServiceTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static SignUpRequest SignUp(string email) => new(email, "Olga", "Acme", "hello@acme.test", "America/New_York", Language: "es");
    private Task<AccountResult> SignIn(string email, string password) => _w.Accounts.SignInAsync(new SignInRequest(email, password), "8.8.8.8");
    private static string? Code(AccountResult r) => (r.Body as AccountError)?.Code;
    private Account Row(string email) => _w.Db.Users.AsNoTracking().Single(a => a.Email == email);

    // ── Sign up ──

    [Fact]
    public async Task SignUp_KnownAndUnknownEmail_AnswerTheSame()
    {
        _w.Account("ana@x.com");
        var known = await _w.Accounts.SignUpAsync(SignUp("ANA@x.com"));
        var unknown = await _w.Accounts.SignUpAsync(SignUp("olga@x.com"));
        Assert.Equal(unknown, known);
        Assert.Equal(202, known.Status);
        Assert.Equal(new[] { ("already_registered", "ana@x.com"), ("verify", "olga@x.com") }, _w.Mail.Sent.Select(m => (m.Kind, m.To)));
    }

    [Fact]
    public async Task SignUp_CreatesTheCompany_OnlyAfterTheEmailIsConfirmed()
    {
        await _w.Accounts.SignUpAsync(SignUp("olga@x.com"));
        Assert.DoesNotContain(_w.Db.Companies, c => c.Name == "Acme");
        Assert.Equal(401, (await SignIn("olga@x.com", Password)).Status);

        var token = _w.Mail.Last("verify").Token;
        Assert.Equal("password_required", Code(await _w.Accounts.VerifyEmailAsync(token, null)));
        Assert.Equal("too_common", Code(await _w.Accounts.VerifyEmailAsync(token, "password123")));
        Assert.Equal(204, (await _w.Accounts.VerifyEmailAsync(token, Password)).Status);
        // The reply to the first time can be lost: whoever holds the link is told to sign in.
        Assert.Equal("already_confirmed", Code(await _w.Accounts.VerifyEmailAsync(token, Password)));
        Assert.Equal("already_confirmed", Code(await _w.Accounts.VerifyEmailAsync(token, null)));
        Assert.Equal(404, (await _w.Accounts.VerifyEmailAsync("not-the-token", null)).Status);

        await _w.SignIn("olga@x.com");
        var me = (MeDto)(await _w.Accounts.MeAsync(Row("olga@x.com").Id)).Body!;
        Assert.Equal(("Acme", "Admin"), (me.Companies.Single().Name, me.Companies.Single().Roles.Single()));
        Assert.True(me.EmailVerified);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreatedFromThePhone_TheOwnerCanClockIn_AndTheCompanyStartsStrict(bool fromPhone)
    {
        await _w.Accounts.SignUpAsync(SignUp("olga@x.com") with { OwnerIsEmployee = fromPhone });
        Assert.Equal(204, (await _w.Accounts.VerifyEmailAsync(_w.Mail.Last("verify").Token, Password)).Status);

        var me = (MeDto)(await _w.Accounts.MeAsync(Row("olga@x.com").Id)).Body!;
        var company = me.Companies.Single().CompanyId;
        // The web stays as it was: no employee record unless the phone asked.
        Assert.Equal(fromPhone, me.Companies.Single().PersonId != null);
        if (fromPhone)
        {
            var person = _w.Db.Persons.AsNoTracking().Single(p => p.CompanyId == company);
            Assert.Equal(("Olga", "olga@x.com", "Active", false), (person.Name, person.Email, person.Status, person.IsSandbox));
            Assert.Equal(person.PersonId, _w.Db.CompanyUserProfiles.AsNoTracking().Single(p => p.CompanyId == company).PersonId);
        }
        Assert.True(me.SecondStepRequired);
        Assert.True(_w.Db.CompanySettings.AsNoTracking().Single(c => c.CompanyId == company).KioskRequireDeviceKey);
    }

    [Fact]
    public async Task SignUp_AnOldZoneName_IsKeptAsOneTheServerHas()
    {
        Assert.Equal(202, (await _w.Accounts.SignUpAsync(SignUp("olga@x.com") with { TimeZone = "Asia/Calcutta" })).Status);
        Assert.Equal(204, (await _w.Accounts.VerifyEmailAsync(_w.Mail.Last("verify").Token, Password)).Status);

        var kept = _w.Db.Companies.Single(c => c.Email == "hello@acme.test").TimeZone;
        Assert.Equal(TimeSpan.FromMinutes(330), TimeZoneInfo.FindSystemTimeZoneById(kept!).BaseUtcOffset);
    }

    [Fact]
    public async Task SignUp_ATimeZoneNobodyKnows_IsRefused() =>
        Assert.Equal("invalid_time_zone", Code(await _w.Accounts.SignUpAsync(SignUp("olga@x.com") with { TimeZone = "Mars/Olympus" })));

    [Theory]
    [InlineData("not-an-email", "hello@acme.test", 400)]
    [InlineData("olga@x.com", "not-an-email", 400)]
    [InlineData("olga@x.com", "A@company.com", 202)]
    public async Task SignUp_BadRequests(string email, string companyEmail, int status) =>
        Assert.Equal(status, (await _w.Accounts.SignUpAsync(SignUp(email) with { CompanyEmail = companyEmail })).Status);

    [Fact]
    public async Task SignUp_CompanyEmailTaken_IsSaidOnlyToTheOwnerOfTheMailbox()
    {
        await _w.Accounts.SignUpAsync(SignUp("olga@x.com") with { CompanyEmail = "A@company.com" });
        Assert.Equal("company_email_taken", Code(await _w.Accounts.VerifyEmailAsync(_w.Mail.Last("verify").Token, Password)));
        await _w.Accounts.SignUpAsync(SignUp("olga@x.com"));
        Assert.Equal(204, (await _w.Accounts.VerifyEmailAsync(_w.Mail.Last("verify").Token, Password)).Status);
    }

    [Fact]
    public async Task AskingAgain_SendsNothing_AndKeepsTheLinkAndTheCompany()
    {
        await _w.Accounts.SignUpAsync(SignUp("olga@x.com"));
        await _w.Accounts.SignUpAsync(SignUp("olga@x.com") with { CompanyName = "Someone else" });
        await _w.Accounts.ResendVerificationAsync("olga@x.com");
        Assert.Equal(1, _w.Mail.Count("verify"));
        Assert.Equal(204, (await _w.Accounts.VerifyEmailAsync(_w.Mail.Last("verify").Token, Password)).Status);
        Assert.Contains(_w.Db.Companies, c => c.Name == "Acme");

        for (var i = 0; i < 3; i++) await _w.Accounts.ForgotPasswordAsync("olga@x.com");
        for (var i = 0; i < 3; i++) await _w.Accounts.SignUpAsync(SignUp("olga@x.com"));
        Assert.Equal((1, 1), (_w.Mail.Count("reset"), _w.Mail.Count("already_registered")));
        Assert.Equal(204, (await _w.Accounts.ResetPasswordAsync(_w.Mail.Last("reset").Token, Other)).Status);
        await _w.Accounts.ForgotPasswordAsync("olga@x.com");
        Assert.Equal(2, _w.Mail.Count("reset"));
    }

    // ── Sign in ──

    [Fact]
    public async Task SignIn_RehashesBcrypt()
    {
        var account = _w.Account("ana@x.com");
        account.PasswordHash = BCrypt.Net.BCrypt.HashPassword("old-short", 4);
        await _w.Db.SaveChangesAsync();
        await _w.SignIn("Ana@X.com ", "old-short");
        Assert.False(AccountPasswordHasher.IsBcrypt(Row("ana@x.com").PasswordHash!));
        await _w.SignIn("ana@x.com", "old-short");
    }

    [Fact]
    public async Task SignIn_KnownAndUnknownEmail_AnswerTheSame_AlsoWhenLocked()
    {
        _w.Account("ana@x.com");
        for (var i = 0; i < 7; i++)
        {
            var known = await SignIn("ana@x.com", "wrong-password");
            Assert.Equal(await SignIn("nobody@x.com", "wrong-password"), known);
            Assert.Equal(i < 5 ? 401 : 429, known.Status);
        }
    }

    [Fact]
    public async Task SignIn_UnknownEmail_ChecksAPasswordToo()
    {
        var hasher = new Mock<IPasswordHasher<Account>>();
        var sut = new AccountService(_w.Db, _w.Clock, hasher.Object, _w.Get<IAccountTokenService>(), _w.Sessions, _w.Mail, _w.Get<ICompanyRegistrationService>(), _w.Get<UnknownEmailLock>());
        await sut.SignInAsync(new SignInRequest("nobody@x.com", "whatever-it-is"), null);
        hasher.Verify(h => h.VerifyHashedPassword(It.IsAny<Account>(), It.IsAny<string>(), "whatever-it-is"), Times.Once);
    }

    [Fact]
    public async Task Lock_LastsTwiceAsLongEachTime_AndRefusesTheRightPassword()
    {
        _w.Account("ana@x.com");
        foreach (var minutes in new[] { 5, 10, 20, 40, 60, 60 })
        {
            for (var i = 0; i < 5; i++) await SignIn("ana@x.com", "wrong-password");
            Assert.Equal(429, (await SignIn("ana@x.com", Password)).Status);
            _w.Clock.Advance(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1));
            Assert.Equal(429, (await SignIn("ana@x.com", Password)).Status);
            _w.Clock.Advance(TimeSpan.FromSeconds(1));
        }
        Assert.Equal(6, _w.Mail.Count("locked"));
        await _w.SignIn("ana@x.com");
        Assert.Equal((0, 0), (Row("ana@x.com").AccessFailedCount, Row("ana@x.com").LockoutRound));
    }

    [Fact]
    public async Task ManyGuessesAtOnce_AreCountedOneByOne()
    {
        _w.Account("ana@x.com");
        var requests = Enumerable.Range(0, 5).Select(_ => _w.NewRequest()).ToList();
        var loaded = new List<(IAccountService Service, Account Account)>();
        foreach (var r in requests)
        {
            var service = (IAccountService)r.ServiceProvider.GetService(typeof(IAccountService))!;
            loaded.Add((service, (await service.FindByEmailAsync("ana@x.com"))!));
        }
        foreach (var (service, account) in loaded) await service.CheckPasswordAsync(account, "wrong-password");
        Assert.NotNull(Row("ana@x.com").LockoutEnd);
        requests.ForEach(r => r.Dispose());
    }

    [Fact]
    public async Task MustCreateAPassword_GetsTheEmail_AndTheSameAnswer()
    {
        var account = _w.Account("ana@x.com", password: null, confirmed: false);
        account.MustResetPassword = true;
        await _w.Db.SaveChangesAsync();
        Assert.Equal(AccountResult.WrongSignIn, await SignIn("ana@x.com", "anything-long"));
        Assert.Equal(AccountResult.WrongSignIn, await SignIn("ana@x.com", "anything-long"));
        Assert.Equal(1, _w.Mail.Count("create_password"));

        Assert.Equal(204, (await _w.Accounts.ResetPasswordAsync(_w.Mail.Last("create_password").Token, Password)).Status);
        await _w.SignIn("ana@x.com");
        Assert.True(Row("ana@x.com").EmailConfirmed);
    }

    [Fact]
    public async Task KeptPassword_SignsIn_AndAsksToConfirmTheEmail()
    {
        _w.Account("ana@x.com", confirmed: false);
        await _w.SignIn("ana@x.com");
        await _w.SignIn("ana@x.com");
        Assert.Equal(1, _w.Mail.Count("verify"));
        Assert.Equal(204, (await _w.Accounts.VerifyEmailAsync(_w.Mail.Last("verify").Token, null)).Status);
        await _w.SignIn("ana@x.com");
    }

    [Fact]
    public async Task Events_SayWhatHappened()
    {
        _w.Account("ana@x.com");
        await SignIn("ana@x.com", "wrong-password");
        await SignIn("ana@x.com", Password);
        await SignIn("nobody@x.com", "wrong-password");
        Assert.Equal(new[] { "wrong_password", "ok", "unknown" }, _w.Db.SignInEvents.OrderBy(e => e.Id).Select(e => e.Result));
        Assert.All(_w.Db.SignInEvents, e => Assert.Equal("8.8.8.8", e.Address));
    }

    // ── Passwords ──

    [Fact]
    public async Task Forgot_AnswersTheSame_AndOnlyWritesToOwners()
    {
        _w.Account("ana@x.com");
        Assert.Equal(await _w.Accounts.ForgotPasswordAsync("nobody@x.com"), await _w.Accounts.ForgotPasswordAsync("ana@x.com"));
        Assert.Equal("ana@x.com", _w.Mail.Sent.Single().To);
        Assert.StartsWith("https://app.loqzen.com/auth/reset-password?token=", _w.Mail.Sent.Single().Link);
    }

    [Fact]
    public async Task Reset_EndsAllSessions_Unlocks_AndABadPasswordKeepsTheLink()
    {
        _w.Account("ana@x.com");
        await _w.SignIn("ana@x.com");
        for (var i = 0; i < 5; i++) await SignIn("ana@x.com", "wrong-password");
        await _w.Accounts.ForgotPasswordAsync("ana@x.com");
        var token = _w.Mail.Last("reset").Token;
        Assert.Equal("too_short", Code(await _w.Accounts.ResetPasswordAsync(token, "short")));
        Assert.Equal(204, (await _w.Accounts.ResetPasswordAsync(token, Other)).Status);
        Assert.NotNull(_w.Db.AccountSessions.Single().EndedAt);
        await _w.SignIn("ana@x.com", Other);
        Assert.Equal(1, _w.Mail.Count("password_changed"));
    }

    [Fact]
    public async Task Change_KeepsThisSession_AndEndsTheOthers()
    {
        var ana = _w.Account("ana@x.com").Id;
        await _w.SignIn("ana@x.com");
        await _w.SignIn("ana@x.com");
        var mine = _w.Db.AccountSessions.First().SessionId;
        Assert.Equal(204, (await _w.Accounts.ChangePasswordAsync(ana, mine, Password, Other)).Status);
        Assert.Equal(mine, _w.Db.AccountSessions.Single(s => s.EndedAt == null).SessionId);
    }

    [Fact]
    public async Task Change_WrongCurrent_CountsAsAFailure()
    {
        var ana = _w.Account("ana@x.com").Id;
        for (var i = 0; i < 5; i++) Assert.Equal(403, (await _w.Accounts.ChangePasswordAsync(ana, null, "wrong-password", Other)).Status);
        Assert.Equal(429, (await _w.Accounts.ChangePasswordAsync(ana, null, Password, Other)).Status);
    }
}
