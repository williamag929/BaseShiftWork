using System;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>Accepts the BCrypt hashes of the older phone logins and asks to rewrite them in Identity's format.</summary>
    public class AccountPasswordHasher : PasswordHasher<Account>
    {
        public AccountPasswordHasher(IOptions<PasswordHasherOptions>? options = null) : base(options) { }

        public static bool IsBcrypt(string hash) => hash.StartsWith("$2", StringComparison.Ordinal);

        public override PasswordVerificationResult VerifyHashedPassword(Account user, string hashedPassword, string providedPassword)
        {
            if (!IsBcrypt(hashedPassword)) return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
            return BCrypt.Net.BCrypt.Verify(providedPassword, hashedPassword) ? PasswordVerificationResult.SuccessRehashNeeded : PasswordVerificationResult.Failed;
        }
    }
}
