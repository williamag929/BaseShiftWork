using System;
using System.Security.Claims;

namespace ShiftWork.Api.Authorization
{
    public static class UserClaims
    {
        public static string? GetUserId(ClaimsPrincipal user) =>
            user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue("user_id")
            ?? user.FindFirstValue("uid")
            ?? user.FindFirstValue(ClaimTypes.Name)
            ?? user.FindFirstValue("sub");

        /// <summary>
        /// The email this session may be matched by inside a company, or null. An email alone proves
        /// nothing: Firebase lets anyone sign up with someone else's address until it is verified, and
        /// an admin of one company can type any address on an employee, so a phone session only counts
        /// in the company that issued it.
        /// </summary>
        public static string? EmailFor(ClaimsPrincipal user, string? companyId)
        {
            // Accounts are linked by id.
            if (AccountId(user) != null) return null;

            var email = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("email");
            if (string.IsNullOrWhiteSpace(email)) return null;

            if (IsApiSession(user))
                return companyId != null && user.FindFirstValue("companyId") == companyId ? email : null;

            return string.Equals(user.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase) ? email : null;
        }

        /// <summary>The account of a session signed for our own accounts, or null for the older logins.</summary>
        public static Guid? AccountId(ClaimsPrincipal user) =>
            user.FindFirstValue("iss") == AccountAccessToken.Issuer && Guid.TryParse(user.FindFirstValue("sub"), out var id) ? id : null;

        public static Guid? SessionId(ClaimsPrincipal user) =>
            Guid.TryParse(user.FindFirstValue(AccountAccessToken.SessionClaim), out var id) ? id : null;

        public static bool IsApiSession(ClaimsPrincipal user) => user.FindFirstValue("iss") == ApiToken.Issuer;
    }
}
