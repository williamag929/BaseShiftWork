using System;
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

        public static string ResolveSecret(IConfiguration configuration, bool isDevelopment)
        {
            var secret = Environment.GetEnvironmentVariable(SecretVariable);
            if (string.IsNullOrWhiteSpace(secret)) secret = configuration["JwtSettings:SecretKey"];

            var problem = string.IsNullOrWhiteSpace(secret) ? "is not set"
                : secret.Length < MinimumLength ? $"is shorter than {MinimumLength} characters"
                : PublishedSecrets.Contains(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))) ? "is a key published in the repository"
                : null;
            if (problem == null) return secret!;
            if (isDevelopment) return DevelopmentSecret;
            throw new InvalidOperationException($"{SecretVariable} {problem}. Set it to a new random value, for example from: openssl rand -base64 48");
        }

        public static SymmetricSecurityKey Key(string secret) => new(Encoding.UTF8.GetBytes(secret));

        public static TokenValidationParameters Validation(string secret) => new()
        {
            ValidateIssuer = true,
            ValidIssuer = Issuer,
            ValidateAudience = true,
            ValidAudience = Audience,
            ValidateLifetime = true,
            IssuerSigningKey = Key(secret),
        };

        /// <summary>The subject is CompanyUser.Uid, which permission checks look up, or the person id when there is no CompanyUser.</summary>
        public static string Create(Person person, string? companyUserUid, string secret, int expirationDays)
        {
            var token = new JwtSecurityToken(
                issuer: Issuer,
                audience: Audience,
                claims: new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, companyUserUid ?? person.PersonId.ToString()),
                    new Claim(ClaimTypes.Email, person.Email),
                    new Claim(ClaimTypes.Name, person.Email),
                    new Claim("companyId", person.CompanyId),
                    new Claim("personId", person.PersonId.ToString()),
                },
                expires: DateTime.UtcNow.AddDays(expirationDays),
                signingCredentials: new SigningCredentials(Key(secret), SecurityAlgorithms.HmacSha256));
            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
