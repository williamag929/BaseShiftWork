using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace ShiftWork.Api.Authorization
{
    /// <summary>The key that signs, and the one before it while sessions signed with it are still alive.</summary>
    public record SigningKeys(string Current, string? Previous);

    /// <summary>
    /// The 15-minute token of an account session. It says who and which session, never what they may do:
    /// rights are read on every request, so a role change applies at once.
    /// </summary>
    public static class AccountAccessToken
    {
        public const string Issuer = "loqzen-accounts";
        public const string Audience = "loqzen";
        public const string SessionClaim = "sid";
        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

        public static string Create(Guid accountId, Guid sessionId, SigningKeys keys, DateTime utcNow) =>
            new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
                issuer: Issuer,
                audience: Audience,
                claims: new[] { new Claim("sub", accountId.ToString()), new Claim(SessionClaim, sessionId.ToString()) },
                expires: utcNow + Lifetime,
                signingCredentials: new SigningCredentials(ApiToken.Key(keys.Current), SecurityAlgorithms.HmacSha256)));

        public static TokenValidationParameters Validation(SigningKeys keys)
        {
            var parameters = ApiToken.Validation(keys.Current, keys.Previous);
            parameters.ValidIssuer = Issuer;
            parameters.ValidAudience = Audience;
            parameters.ClockSkew = TimeSpan.FromSeconds(30);
            return parameters;
        }
    }
}
