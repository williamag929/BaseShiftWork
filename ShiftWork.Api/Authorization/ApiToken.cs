using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Authorization
{
    /// <summary>The sessions this API signs for the phone app. The writer and the reader share these values on purpose.</summary>
    public static class ApiToken
    {
        public const string Issuer = "loqzen-api";
        public const string Audience = "loqzen-mobile";
        public const string SecretVariable = "JWT_SECRET_KEY";

        private const string DevelopmentSecret = "development-only-key-never-used-on-a-server";
        private const int MinimumLength = 32;

        // SHA-256 of keys that were committed to this public repository. Anyone can sign with them.
        private static readonly string[] PublishedSecrets =
        {
            "DCF64E011A99062D9D6676F599B82C9613DBF7B8CAD77B7A178DE16B93D41982",
            "AF0C1049FD55D6183C59F0C5B8414C66C9DE20022AAB64F583B46D8EB6E63FD5",
        };

        public const string PreviousSecretVariable = "JWT_SECRET_KEY_PREVIOUS";

        /// <summary>The key before the current one, so changing it signs nobody out. Usually null.</summary>
        public static string? ResolvePrevious(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            return Problem(value) is { } problem
                ? throw new InvalidOperationException($"{PreviousSecretVariable} {problem}. Remove it.")
                : value;
        }

        private static string? Problem(string? secret) =>
            string.IsNullOrWhiteSpace(secret) ? "is not set"
                : secret.Length < MinimumLength ? $"is shorter than {MinimumLength} characters"
                : PublishedSecrets.Contains(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))) ? "is a key published in the repository"
                : null;

        public static string ResolveSecret(IConfiguration configuration, bool isDevelopment)
        {
            var secret = Environment.GetEnvironmentVariable(SecretVariable);
            if (string.IsNullOrWhiteSpace(secret)) secret = configuration["JwtSettings:SecretKey"];

            var problem = Problem(secret);
            if (problem == null) return secret!;
            if (isDevelopment) return DevelopmentSecret;
            throw new InvalidOperationException($"{SecretVariable} {problem}. Set it to a new random value, for example from: openssl rand -base64 48");
        }

        public static SymmetricSecurityKey Key(string secret) => new(Encoding.UTF8.GetBytes(secret));

        public static TokenValidationParameters Validation(string secret, string? previous = null) => new()
        {
            ValidateIssuer = true,
            ValidIssuer = Issuer,
            ValidateAudience = true,
            ValidAudience = Audience,
            ValidateLifetime = true,
            IssuerSigningKeys = previous == null ? new[] { Key(secret) } : new[] { Key(secret), Key(previous) },
        };

        /// <summary>The subject is CompanyUser.Uid, which permission checks look up, or the person id when there is no CompanyUser.</summary>
        public static string Create(Person person, string? companyUserUid, string secret, int expirationDays, Guid? sessionId = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, companyUserUid ?? person.PersonId.ToString()),
                new(ClaimTypes.Email, person.Email),
                new(ClaimTypes.Name, person.Email),
                new("companyId", person.CompanyId),
                new("personId", person.PersonId.ToString()),
            };
            // People with an account get a session that can be ended, also in apps that can't renew it.
            if (sessionId != null) claims.Add(new Claim(AccountAccessToken.SessionClaim, sessionId.Value.ToString()));

            var token = new JwtSecurityToken(
                issuer: Issuer,
                audience: Audience,
                claims: claims,
                expires: DateTime.UtcNow.AddDays(expirationDays),
                signingCredentials: new SigningCredentials(Key(secret), SecurityAlgorithms.HmacSha256));
            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
