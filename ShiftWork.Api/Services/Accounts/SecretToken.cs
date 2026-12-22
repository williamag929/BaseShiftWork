using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>A random secret for one person. The database only keeps its hash.</summary>
    public static class SecretToken
    {
        public static (string Token, string Hash) Create()
        {
            var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
            return (token, Hash(token));
        }

        public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
