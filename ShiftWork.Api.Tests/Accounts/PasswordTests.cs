using Microsoft.AspNetCore.Identity;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Accounts;

public class PasswordTests
{
    private readonly AccountPasswordHasher _hasher = new();

    [Fact]
    public void OldBcryptHash_IsAccepted_AndAskedToRehash()
    {
        var old = BCrypt.Net.BCrypt.HashPassword("secret-one", 4);
        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, _hasher.VerifyHashedPassword(new Account(), old, "secret-one"));
        Assert.Equal(PasswordVerificationResult.Failed, _hasher.VerifyHashedPassword(new Account(), old, "secret-two"));
    }

    [Fact]
    public void NewHash_IsNotRehashed()
    {
        var hash = _hasher.HashPassword(new Account(), "secret-one");
        Assert.Equal(PasswordVerificationResult.Success, _hasher.VerifyHashedPassword(new Account(), hash, "secret-one"));
        Assert.Equal(PasswordVerificationResult.Failed, _hasher.VerifyHashedPassword(new Account(), hash, "secret-two"));
    }

    [Theory]
    [InlineData(null, "too_short")]
    [InlineData("short", "too_short")]
    [InlineData("password123", "too_common")]
    [InlineData("PASSWORD123", "too_common")]
    [InlineData("Ana@Roofing.com", "same_as_email")]
    [InlineData("tejas rojas 2027", null)]
    [InlineData("ñandúes en la azotea", null)]
    public void Rules(string? password, string? problem) => Assert.Equal(problem, PasswordRules.Problem(password, "ana@roofing.com"));
}

public class AccountTokenServiceTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    private readonly Account _ana;
    private IAccountTokenService Tokens => _w.Get<IAccountTokenService>();
    public AccountTokenServiceTests() => _ana = _w.Account("ana@x.com");
    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task WorksOnce_AndOnlyForItsPurpose()
    {
        var token = await Tokens.CreateAsync(_ana.Id, TokenPurpose.Reset);
        Assert.Null(await Tokens.FindAsync(token, TokenPurpose.Verify));
        var found = await Tokens.FindAsync(token, TokenPurpose.Reset);
        Assert.True(await Tokens.UseAsync(found!));
        Assert.Null(await Tokens.FindAsync(token, TokenPurpose.Reset));
    }

    [Theory]
    [InlineData(TokenPurpose.Reset, 30)]
    [InlineData(TokenPurpose.Create, 24 * 60)]
    [InlineData(TokenPurpose.Verify, 24 * 60)]
    [InlineData(TokenPurpose.SecondStep, 5)]
    public async Task Expires(string purpose, int minutes)
    {
        var token = await Tokens.CreateAsync(_ana.Id, purpose);
        _w.Clock.Advance(TimeSpan.FromMinutes(minutes - 1));
        Assert.NotNull(await Tokens.FindAsync(token, purpose));
        _w.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(await Tokens.FindAsync(token, purpose));
    }

    [Fact]
    public async Task ANewToken_CancelsTheOlder()
    {
        var first = await Tokens.CreateAsync(_ana.Id, TokenPurpose.Reset);
        var second = await Tokens.CreateAsync(_ana.Id, TokenPurpose.Reset);
        Assert.Null(await Tokens.FindAsync(first, TokenPurpose.Reset));
        Assert.NotNull(await Tokens.FindAsync(second, TokenPurpose.Reset));
        Assert.DoesNotContain(_w.Db.AccountTokens.Select(t => t.Hash).ToList(), h => h == second);
    }

    [Fact]
    public async Task UsedAtTheSameMoment_OnlyOneWins()
    {
        var token = await Tokens.CreateAsync(_ana.Id, TokenPurpose.Reset);
        using var other = _w.NewRequest();
        var there = (IAccountTokenService)other.ServiceProvider.GetService(typeof(IAccountTokenService))!;
        var a = await Tokens.FindAsync(token, TokenPurpose.Reset);
        var b = await there.FindAsync(token, TokenPurpose.Reset);
        Assert.True(await Tokens.UseAsync(a!));
        Assert.False(await there.UseAsync(b!));
    }
}
