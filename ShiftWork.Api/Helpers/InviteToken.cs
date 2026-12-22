using System;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Helpers
{
    /// <summary>A pending invitation is a CompanyUser whose Uid is the token. The email promises 7 days.</summary>
    public static class InviteToken
    {
        public const string Prefix = "invite_";
        public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

        /// <summary>What clients see instead of a pending token. It keeps the prefix they check for.</summary>
        public const string Hidden = Prefix + "pending";

        public static string Mask(string uid) => uid.StartsWith(Prefix, StringComparison.Ordinal) ? Hidden : uid;

        public static bool IsValid(CompanyUser pending) =>
            pending.Uid.StartsWith(Prefix, StringComparison.Ordinal) && pending.UpdatedAt > DateTime.UtcNow - Lifetime;
    }
}
