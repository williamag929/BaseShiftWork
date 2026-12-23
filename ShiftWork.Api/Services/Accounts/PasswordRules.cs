using System;
using System.Collections.Generic;
using System.IO;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>Length and a list of common passwords. No symbol rules: they lead to predictable passwords.</summary>
    public static class PasswordRules
    {
        public const int MinimumLength = 10;
        public const int MaximumLength = 200;

        private static readonly Lazy<HashSet<string>> Common = new(() =>
            new HashSet<string>(File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Resources", "common-passwords.txt")), StringComparer.OrdinalIgnoreCase));

        public static bool IsCommon(string password) => Common.Value.Contains(password.Trim());

        /// <summary>A code the clients translate, or null when the password is fine.</summary>
        public static string? Problem(string? password, string email)
        {
            if (password == null || password.Length < MinimumLength) return "too_short";
            if (password.Length > MaximumLength) return "too_long";
            if (string.Equals(password.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase)) return "same_as_email";
            return IsCommon(password) ? "too_common" : null;
        }
    }
}
