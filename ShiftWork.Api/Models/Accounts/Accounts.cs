using System;
using Microsoft.AspNetCore.Identity;

namespace ShiftWork.Api.Models
{
    /// <summary>One person's login, shared by every company they belong to.</summary>
    public class Account : IdentityUser<Guid>
    {
        public string DisplayName { get; set; } = string.Empty;
        public string? PreferredLanguage { get; set; }
        public DateTime CreatedAt { get; set; }

        /// <summary>No password from the older logins could be trusted, so the owner of the mailbox creates one.</summary>
        public bool MustResetPassword { get; set; }

        /// <summary>How many times in a row sign-in was locked. Each round lasts twice as long.</summary>
        public int LockoutRound { get; set; }

        /// <summary>The company asked for at sign-up, created once the email is verified. JSON.</summary>
        public string? PendingCompany { get; set; }

        /// <summary>The last second-step code used, hashed, so nobody can use it again while it is valid.</summary>
        public string? LastCodeHash { get; set; }
    }

    public class AccountSession
    {
        public Guid SessionId { get; set; }
        public Guid AccountId { get; set; }
        public Account Account { get; set; } = null!;
        public string Client { get; set; } = AccountClients.Phone;
        public string? Device { get; set; }
        public bool Remember { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastUsedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public string? EndReason { get; set; }
    }

    public static class AccountClients
    {
        public const string Phone = "phone";
        public const string Web = "web";

        /// <summary>Installed phone apps that can't renew a session.</summary>
        public const string OldPhone = "phone_old";
    }

    /// <summary>A renewal token. Each use creates a child, so a copied token shows up as two branches.</summary>
    public class AccountSessionToken
    {
        public long Id { get; set; }
        public Guid SessionId { get; set; }
        public AccountSession Session { get; set; } = null!;
        public string Hash { get; set; } = string.Empty;
        public long? ParentId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UsedAt { get; set; }
    }

    /// <summary>A link or ticket that works once.</summary>
    public class AccountToken
    {
        public long Id { get; set; }
        public Guid AccountId { get; set; }
        public Account Account { get; set; } = null!;
        public string Purpose { get; set; } = string.Empty;
        public string Hash { get; set; } = string.Empty;
        public string? Data { get; set; }
        public int Tries { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? UsedAt { get; set; }
    }

    public class Invitation
    {
        public Guid InvitationId { get; set; }
        public string CompanyId { get; set; } = string.Empty;
        public int PersonId { get; set; }
        public string Email { get; set; } = string.Empty;

        /// <summary>Comma separated.</summary>
        public string RoleIds { get; set; } = string.Empty;
        public string Hash { get; set; } = string.Empty;

        /// <summary>CompanyUserId of the inviter, whose rights are checked again on accepting.</summary>
        public string? InvitedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? AcceptedAt { get; set; }
        public DateTime? CancelledAt { get; set; }
    }

    public class SignInEvent
    {
        public long Id { get; set; }
        public Guid? AccountId { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Result { get; set; } = string.Empty;
        public string? Device { get; set; }
        public string? Address { get; set; }
        public DateTime At { get; set; }
    }
}
