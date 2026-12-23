using System;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Data
{
    public static class AccountModelConfiguration
    {
        private const int HashLength = 64;
        // Identity chooses these lengths from its options, and "dotnet ef" creates the context without them. Written
        // here, both see one model. If they don't, Migrate() refuses to start the server.
        private const int KeyLength = 128;

        public static void Apply(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Account>(e =>
            {
                e.ToTable("Accounts");
                e.Property(a => a.DisplayName).HasMaxLength(200);
                e.Property(a => a.PreferredLanguage).HasMaxLength(10);
                e.Property(a => a.PhoneNumber).HasMaxLength(256);
                e.Property(a => a.LastCodeHash).HasMaxLength(HashLength);
                e.HasIndex(a => a.NormalizedEmail).HasDatabaseName("EmailIndex").IsUnique();
            });
            modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("AccountClaims");
            modelBuilder.Entity<IdentityUserLogin<Guid>>(e =>
            {
                e.ToTable("AccountLogins");
                e.Property(l => l.LoginProvider).HasMaxLength(KeyLength);
                e.Property(l => l.ProviderKey).HasMaxLength(KeyLength);
            });
            modelBuilder.Entity<IdentityUserToken<Guid>>(e =>
            {
                e.ToTable("AccountAuthenticators");
                e.Property(t => t.LoginProvider).HasMaxLength(KeyLength);
                e.Property(t => t.Name).HasMaxLength(KeyLength);
            });

            modelBuilder.Entity<AccountSession>(e =>
            {
                e.ToTable("AccountSessions");
                e.HasKey(s => s.SessionId);
                e.Property(s => s.SessionId).ValueGeneratedNever();
                e.Property(s => s.Client).HasMaxLength(20);
                e.Property(s => s.Device).HasMaxLength(100);
                e.Property(s => s.EndReason).HasMaxLength(30);
                e.HasOne(s => s.Account).WithMany().HasForeignKey(s => s.AccountId).OnDelete(DeleteBehavior.Cascade);
            });

            // UsedAt as concurrency token: when two requests use the same token at once, only one saves.
            modelBuilder.Entity<AccountSessionToken>(e =>
            {
                e.ToTable("AccountSessionTokens");
                e.Property(t => t.Hash).HasMaxLength(HashLength);
                e.HasIndex(t => t.Hash).IsUnique();
                e.HasIndex(t => t.ParentId);
                e.Property(t => t.UsedAt).IsConcurrencyToken();
                e.HasOne(t => t.Session).WithMany().HasForeignKey(t => t.SessionId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AccountToken>(e =>
            {
                e.ToTable("AccountTokens");
                e.Property(t => t.Purpose).HasMaxLength(20);
                e.Property(t => t.Hash).HasMaxLength(HashLength);
                e.HasIndex(t => t.Hash).IsUnique();
                e.Property(t => t.UsedAt).IsConcurrencyToken();
                e.Property(t => t.Tries).IsConcurrencyToken();
                e.HasOne(t => t.Account).WithMany().HasForeignKey(t => t.AccountId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Invitation>(e =>
            {
                e.ToTable("Invitations");
                e.Property(i => i.InvitationId).ValueGeneratedNever();
                e.Property(i => i.CompanyId).HasMaxLength(450);
                e.Property(i => i.Email).HasMaxLength(256);
                e.Property(i => i.RoleIds).HasMaxLength(1000);
                e.Property(i => i.InvitedBy).HasMaxLength(450);
                e.Property(i => i.Hash).HasMaxLength(HashLength);
                e.HasIndex(i => i.Hash).IsUnique();
                e.HasIndex(i => new { i.CompanyId, i.PersonId });
                e.Property(i => i.AcceptedAt).IsConcurrencyToken();
                e.Property(i => i.CancelledAt).IsConcurrencyToken();
            });

            modelBuilder.Entity<SignInEvent>(e =>
            {
                e.ToTable("SignInEvents");
                e.Property(s => s.Email).HasMaxLength(256);
                e.Property(s => s.Result).HasMaxLength(30);
                e.Property(s => s.Device).HasMaxLength(100);
                e.Property(s => s.Address).HasMaxLength(64);
                e.HasIndex(s => s.At);
                e.HasIndex(s => s.AccountId);
            });

            // The indexes with a filter do not serve "everyone in this company", but EF drops the plain ones for them.
            modelBuilder.Entity<Person>().HasIndex(p => p.CompanyId);
            modelBuilder.Entity<CompanyUser>().HasIndex(u => u.CompanyId);
            modelBuilder.Entity<Person>().HasOne<Account>().WithMany().HasForeignKey(p => p.AccountId).OnDelete(DeleteBehavior.ClientSetNull);
            modelBuilder.Entity<Person>().HasIndex(p => new { p.CompanyId, p.AccountId }).IsUnique().HasFilter("\"AccountId\" IS NOT NULL");
            modelBuilder.Entity<CompanyUser>().HasOne<Account>().WithMany().HasForeignKey(u => u.AccountId).OnDelete(DeleteBehavior.ClientSetNull);
            modelBuilder.Entity<CompanyUser>().HasIndex(u => new { u.CompanyId, u.AccountId }).IsUnique().HasFilter("\"AccountId\" IS NOT NULL");
        }
    }
}
