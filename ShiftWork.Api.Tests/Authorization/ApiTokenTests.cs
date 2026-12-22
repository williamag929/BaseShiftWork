using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Models;
using Xunit;

namespace ShiftWork.Api.Tests.Authorization;

public class ApiTokenTests
{
    private const string Good = "a-new-random-key-for-this-test-0123456789";
    private static readonly Person Ana = new() { PersonId = 5, CompanyId = "77", Email = "ana@x.com", Name = "Ana" };

    private static IConfiguration Config(string? secret) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["JwtSettings:SecretKey"] = secret }).Build();

    [Fact]
    public void ASignedSession_IsAcceptedByTheApi()
    {
        var token = ApiToken.Create(Ana, "api_1", Good, 1);
        var user = new JwtSecurityTokenHandler().ValidateToken(token, ApiToken.Validation(Good), out _);
        Assert.Equal("5", user.FindFirstValue("personId"));
        Assert.True(UserClaims.IsApiSession(user));
    }

    [Fact]
    public void ASessionSignedWithAnotherKey_IsRefused()
    {
        var token = ApiToken.Create(Ana, "api_1", Good + "x", 1);
        Assert.ThrowsAny<SecurityTokenException>(() => new JwtSecurityTokenHandler().ValidateToken(token, ApiToken.Validation(Good), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("CHANGE_THIS_TO_A_LONG_RANDOM_SECRET_KEY_AT_LEAST_32_CHARS_LONG")]
    public void MissingShortOrPublishedKey_StopsAServer(string? secret)
    {
        var error = Assert.Throws<InvalidOperationException>(() => ApiToken.ResolveSecret(Config(secret), isDevelopment: false));
        Assert.Contains("JWT_SECRET_KEY", error.Message);
        Assert.NotEmpty(ApiToken.ResolveSecret(Config(secret), isDevelopment: true));
    }

    [Fact]
    public void AGoodKey_IsUsed() => Assert.Equal(Good, ApiToken.ResolveSecret(Config(Good), isDevelopment: false));

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    public void Appsettings_HoldNoKey(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "ShiftWork.Api", "Controllers"))) folder = folder.Parent;
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder!.FullName, "ShiftWork.Api", file)));
        Assert.False(json.RootElement.GetProperty("JwtSettings").TryGetProperty("SecretKey", out _));
    }
}
