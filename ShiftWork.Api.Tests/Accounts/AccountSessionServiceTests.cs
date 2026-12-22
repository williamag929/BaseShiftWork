using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Accounts;

public class AccountSessionServiceTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    private readonly Account _ana;
    public AccountSessionServiceTests() => _ana = _w.Account("ana@x.com");
    public void Dispose() => _w.Dispose();

    private Task<SessionTokens> Start(string client = "phone", bool remember = false) => _w.Sessions.StartAsync(_ana, client, "Pixel", remember);
    private async Task<string?> Renew(string token, bool fromCookie = false) => (await _w.Sessions.RenewAsync(token, fromCookie))?.RenewalToken;
    private string? EndReason => _w.Db.AccountSessions.AsNoTracking().Single().EndReason;

    [Fact]
    public async Task Renew_GivesANewToken_AndKeepsNoTokenInTheDatabase()
    {
        var first = (await Start()).RenewalToken;
        var second = await Renew(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.NotNull(await Renew(second!));
        Assert.DoesNotContain(_w.Db.AccountSessionTokens.Select(t => t.Hash).ToList(), h => h == first || h == second);
    }

    [Fact]
    public async Task LostAnswer_CanBeRetriedHoursLater()
    {
        var token = (await Start()).RenewalToken;
        await Renew(token);
        _w.Clock.Advance(TimeSpan.FromHours(9));
        var again = await Renew(token);
        Assert.NotNull(again);
        Assert.NotNull(await Renew(again!));
        Assert.Null(EndReason);
    }

    [Fact]
    public async Task OldTokenAfterTheNewOneWasUsed_EndsTheSession()
    {
        var stolen = (await Start()).RenewalToken;
        var second = await Renew(stolen);
        var third = await Renew(second!);
        Assert.Null(await Renew(stolen));
        Assert.Equal("reused", EndReason);
        Assert.Null(await Renew(third!));
        Assert.Equal(1, _w.Mail.Count(AccountEmailKind.SessionReused));
    }

    [Fact]
    public async Task TwoBrothersUsed_EndsTheSession()
    {
        var token = (await Start()).RenewalToken;
        var a = await Renew(token);
        var b = await Renew(token);
        Assert.NotNull(await Renew(a!));
        Assert.Null(await Renew(b!));
        Assert.Equal("reused", EndReason);
    }

    [Fact]
    public async Task TooManyRetries_EndTheSession()
    {
        var token = (await Start()).RenewalToken;
        for (var i = 0; i < 100; i++) Assert.NotNull(await Renew(token));
        Assert.Null(await Renew(token));
        Assert.Equal("reused", EndReason);
    }

    [Fact]
    public async Task SameTokenTwiceAtOnce_BothGetAnAnswer()
    {
        var token = (await Start()).RenewalToken;
        using var one = _w.NewRequest();
        using var two = _w.NewRequest();
        var answers = await Task.WhenAll(new[] { one, two }.Select(r => r.ServiceProvider.GetRequiredService<IAccountSessionService>().RenewAsync(token, false)));
        Assert.All(answers, Assert.NotNull);
    }

    [Theory]
    [InlineData("phone", false, 60 * 24)]
    [InlineData("web", false, 12)]
    [InlineData("web", true, 30 * 24)]
    public async Task Expires(string client, bool remember, int hours)
    {
        var token = (await Start(client, remember)).RenewalToken;
        _w.Clock.Advance(TimeSpan.FromHours(hours) - TimeSpan.FromMinutes(1));
        var next = await Renew(token, client == "web");
        Assert.NotNull(next);
        // In use, a phone or a remembered browser stays signed in. Otherwise the time counts from signing in.
        _w.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(client == "phone" || remember, await Renew(next!, client == "web") != null);
    }

    [Fact]
    public async Task EndedSession_IsRefusedAtOnce()
    {
        var tokens = await Start();
        var id = _w.Db.AccountSessions.Single().SessionId;
        Assert.True(await _w.Sessions.IsOpenAsync(id));
        Assert.False(await _w.Sessions.EndAsync(Guid.NewGuid(), id, "not theirs"));
        Assert.True(await _w.Sessions.EndAsync(_ana.Id, id, "test"));
        Assert.False(await _w.Sessions.IsOpenAsync(id));
        ((MemoryCache)_w.Cache).Clear(); // another server, or a minute later
        Assert.False(await _w.Sessions.IsOpenAsync(id));
        Assert.Null(await Renew(tokens.RenewalToken));
    }

    [Fact]
    public async Task OldTokens_AreCleanedUp_WithoutSigningOut()
    {
        var token = (await Start()).RenewalToken;
        for (var day = 0; day < 20; day++)
        {
            _w.Clock.Advance(TimeSpan.FromDays(1));
            token = (await Renew(token))!;
        }
        Assert.InRange(_w.Db.AccountSessionTokens.Count(), 2, 10);
        Assert.Null(EndReason);
    }

    [Fact]
    public async Task ACopiedToken_IsStillFound_AfterTheCleanUp()
    {
        var first = (await Start()).RenewalToken;
        var phone = await Renew(first);
        var thief = await Renew(first);
        for (var day = 0; day < 20; day++)
        {
            _w.Clock.Advance(TimeSpan.FromDays(1));
            thief = await Renew(thief!);
        }
        Assert.Null(await Renew(phone!));
        Assert.Equal("reused", EndReason);
        Assert.Null(await Renew(thief!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("made-up")]
    public async Task UnknownToken_IsRefused(string token) => Assert.Null(await Renew(token));

    [Fact]
    public async Task AccessToken_HasOnlyAccountAndSession()
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken((await Start()).AccessToken);
        Assert.Equal(new[] { "aud", "exp", "iss", "sid", "sub" }, jwt.Claims.Select(c => c.Type).Order());
        Assert.Equal(_ana.Id.ToString(), jwt.Subject);
    }

    private static readonly SigningKeys Old = new("the-key-before-the-current-one-0123456789", null);
    private static void Validate(string token, SigningKeys keys) => new JwtSecurityTokenHandler().ValidateToken(token, AccountAccessToken.Validation(keys), out _);

    [Fact]
    public void AccessToken_After15Minutes_IsRefused()
    {
        var keys = AccountsWorld.Keys;
        Validate(AccountAccessToken.Create(_ana.Id, Guid.NewGuid(), keys, DateTime.UtcNow.AddMinutes(-14)), keys);
        Assert.Throws<SecurityTokenExpiredException>(() => Validate(AccountAccessToken.Create(_ana.Id, Guid.NewGuid(), keys, DateTime.UtcNow.AddMinutes(-16)), keys));
    }

    [Fact]
    public void PreviousKey_StillValidates_AndOnlyWhileItIsSet()
    {
        var token = AccountAccessToken.Create(_ana.Id, Guid.NewGuid(), Old, DateTime.UtcNow);
        Validate(token, AccountsWorld.Keys with { Previous = Old.Current });
        Assert.ThrowsAny<SecurityTokenException>(() => Validate(token, AccountsWorld.Keys));
        // A phone session of the older routes is not an account session.
        var phone = ApiToken.Create(new Person { PersonId = 1, CompanyId = "A", Email = "a@x.com" }, "u", AccountsWorld.Keys.Current, 1);
        Assert.ThrowsAny<SecurityTokenException>(() => Validate(phone, AccountsWorld.Keys));
    }

    [Fact]
    public void PreviousKey_ShortOrPublished_StopsTheServer()
    {
        Assert.Null(ApiToken.ResolvePrevious(""));
        Assert.Equal(Old.Current, ApiToken.ResolvePrevious(Old.Current));
        Assert.Throws<InvalidOperationException>(() => ApiToken.ResolvePrevious("short"));
        Assert.Throws<InvalidOperationException>(() => ApiToken.ResolvePrevious("CHANGE_THIS_TO_A_LONG_RANDOM_SECRET_KEY_AT_LEAST_32_CHARS_LONG"));
    }
}
