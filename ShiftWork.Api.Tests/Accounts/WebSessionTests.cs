using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting.Internal;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

/// <summary>A browser gets its renewal token only in a cookie its scripts can't read.</summary>
public class WebSessionTests : IDisposable
{
    private const string Ours = "https://app.loqzen.com";
    private readonly AccountsWorld _w = new();
    private DefaultHttpContext _http = new();

    public WebSessionTests() => _w.Account("ana@x.com");
    public void Dispose() => _w.Dispose();

    private AccountController Call(string? cookie = null, string? origin = Ours, string environment = "Production")
    {
        _http = new DefaultHttpContext();
        if (cookie != null) _http.Request.Headers.Cookie = $"{WebSessionCookie.Name}={Uri.EscapeDataString(cookie)}";
        if (origin != null) _http.Request.Headers.Origin = origin;
        return new AccountController(_w.Accounts, _w.Sessions, _w.Get<ISecondStepService>(), _w.Get<IInvitationService>(), new HostingEnvironment { EnvironmentName = environment })
        { ControllerContext = new ControllerContext { HttpContext = _http } };
    }

    private string SetCookie => _http.Response.Headers.SetCookie.ToString();
    private string Token => Uri.UnescapeDataString(SetCookie.Split(';')[0].Split('=', 2)[1]);
    private static object? Body(IActionResult result) => (result as ObjectResult)?.Value;
    private static int? Status(IActionResult result) => result switch { ObjectResult o => o.StatusCode ?? 200, StatusCodeResult s => s.StatusCode, _ => null };

    private async Task<string> SignIn(bool remember = false)
    {
        var body = Body(await Call().SignIn(new SignInRequest("ana@x.com", Password, "web", "Chrome", remember)));
        Assert.IsType<WebSession>(body);
        Assert.DoesNotContain("renewal", JsonSerializer.Serialize(body), StringComparison.OrdinalIgnoreCase);
        return Token;
    }

    [Fact]
    public async Task WebSignIn_PutsTheRenewalTokenOnlyInTheCookie()
    {
        await SignIn();
        foreach (var part in new[] { "__Secure-loqzen=", "path=/api/auth", "secure", "samesite=lax", "httponly" }) Assert.Contains(part, SetCookie);
    }

    [Fact]
    public async Task WebSignIn_AtAnotherAddress_SaysSo_InsteadOfFailingAtTheFirstReload()
    {
        var result = await Call(origin: "https://old.loqzen.com").SignIn(new SignInRequest("ana@x.com", Password, "web", "Chrome"));
        Assert.Equal(403, Status(result));
        Assert.Equal("other_address", Assert.IsType<AccountError>(Body(result)).Code);
        Assert.Empty(_w.Db.AccountSessions);
    }

    [Fact]
    public async Task PhoneSignIn_IsUnchanged()
    {
        var body = Assert.IsType<SessionTokens>(Body(await Call().SignIn(new SignInRequest("ana@x.com", Password, "phone", "Pixel"))));
        Assert.NotEmpty(body.RenewalToken);
        Assert.Empty(SetCookie);
        Assert.Equal(new[] { "AccessToken", "AccessExpiresAt", "RenewalToken", "SessionExpiresAt" }, JsonDocument.Parse(JsonSerializer.Serialize(body)).RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(200, Status(await Call().Renew(new RenewRequest(body.RenewalToken))));
    }

    [Fact]
    public async Task Renew_ReadsAndReplacesTheCookie()
    {
        var first = await SignIn();
        Assert.IsType<WebSession>(Body(await Call(first).Renew(new RenewRequest())));
        var second = Token;
        Assert.NotEqual(first, second);
        Assert.Equal(200, Status(await Call(second).Renew(new RenewRequest())));
    }

    [Fact]
    public async Task ATokenOnlyWorksWhereItBelongs_AndIsNotSpentByTrying()
    {
        var web = await SignIn();
        Assert.Equal(401, Status(await Call().Renew(new RenewRequest(web))));
        Assert.Equal(200, Status(await Call(web).Renew(new RenewRequest())));

        var phone = (await _w.SignIn("ana@x.com")).RenewalToken;
        Assert.Equal(401, Status(await Call(phone).Renew(new RenewRequest())));
        Assert.Equal(200, Status(await Call().Renew(new RenewRequest(phone))));
        Assert.All(_w.Db.AccountSessions, s => Assert.Null(s.EndedAt));
    }

    [Theory]
    [InlineData("https://evil.com", "Production", 403)]
    [InlineData(null, "Production", 403)]
    [InlineData("null", "Production", 403)]
    [InlineData("https://app.loqzen.com.evil.com", "Production", 403)]
    [InlineData("http://app.loqzen.com", "Production", 403)]
    [InlineData("http://localhost:4200", "Production", 403)]
    [InlineData("http://localhost:4200", "Development", 200)]
    [InlineData(Ours, "Production", 200)]
    public async Task Renew_NeedsOurOrigin(string? origin, string environment, int expected)
    {
        var cookie = await SignIn();
        Assert.Equal(expected, Status(await Call(cookie, origin, environment).Renew(new RenewRequest())));
        if (expected == 403) Assert.Null(_w.Db.AccountSessionTokens.Single().UsedAt);
    }

    [Fact]
    public async Task WithoutRemember_TheCookieHasNoExpiry_AndTheSessionLasts12Hours()
    {
        var cookie = await SignIn();
        Assert.DoesNotContain("expires", SetCookie);
        _w.Clock.Advance(TimeSpan.FromHours(6));
        await Call(cookie).Renew(new RenewRequest());
        cookie = Token;
        _w.Clock.Advance(TimeSpan.FromHours(6));
        Assert.Equal(401, Status(await Call(cookie).Renew(new RenewRequest())));
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie);
    }

    [Fact]
    public async Task WithRemember_EveryRenewalMovesTheEnd30Days()
    {
        var cookie = await SignIn(remember: true);
        for (var i = 0; i < 4; i++)
        {
            _w.Clock.Advance(TimeSpan.FromDays(29));
            var session = Assert.IsType<WebSession>(Body(await Call(cookie).Renew(new RenewRequest())));
            Assert.Equal(_w.Clock.GetUtcNow().UtcDateTime.AddDays(30), session.SessionExpiresAt);
            Assert.Contains("expires=", SetCookie);
            cookie = Token;
        }
        _w.Clock.Advance(TimeSpan.FromDays(31));
        Assert.Equal(401, Status(await Call(cookie).Renew(new RenewRequest())));
    }

    [Fact]
    public async Task SignOut_EndsTheSession_AndClearsTheCookie()
    {
        var cookie = await SignIn();
        var session = _w.Db.AccountSessions.Single();
        var controller = Call(cookie);
        _http.User = new(new System.Security.Claims.ClaimsIdentity(new System.Security.Claims.Claim[] { new("iss", Api.Authorization.AccountAccessToken.Issuer), new("sub", session.AccountId.ToString()), new("sid", session.SessionId.ToString()) }, "Bearer"));
        Assert.Equal(204, Status(await controller.EndCurrentSession()));
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie);
        Assert.Equal(401, Status(await Call(cookie).Renew(new RenewRequest())));
    }

    [Fact]
    public async Task ConfirmingAnEmailWithANewPassword_OpensTheSession_ButALinkAloneNever()
    {
        await _w.Accounts.SignUpAsync(new SignUpRequest("new@x.com", "Luis", "Techos Luis", "info@luis.com", "America/New_York"));
        var token = _w.Mail.Last(AccountEmailKind.Verify).Token;
        Assert.IsType<WebSession>(Body(await Call().VerifyEmail(new VerifyEmailRequest(token, Password, "web", "Chrome"))));
        Assert.NotEmpty(SetCookie);
        Assert.Equal("Verified", _w.Db.Companies.Single(c => c.Name == "Techos Luis").OnboardingStatus);

        _w.Account("old@x.com", confirmed: false);
        await _w.Accounts.ResendVerificationAsync("old@x.com");
        Assert.Equal(204, Status(await Call().VerifyEmail(new VerifyEmailRequest(_w.Mail.Last(AccountEmailKind.Verify).Token, null, "web", "Chrome"))));
        Assert.Empty(SetCookie);
    }
}
