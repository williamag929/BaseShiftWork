using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public static class TokenPurpose
    {
        public const string Verify = "verify";
        public const string Reset = "reset";

        /// <summary>Like a reset, for people who come from an older login and never chose a password here.</summary>
        public const string Create = "create";
        public const string SecondStep = "second_step";
    }

    public interface IAccountTokenService
    {
        /// <summary>Creates a token and cancels the earlier ones of the same purpose.</summary>
        Task<string> CreateAsync(Guid accountId, string purpose, string? data = null);

        /// <summary>The open token, still unused, or null.</summary>
        Task<AccountToken?> FindAsync(string token, params string[] purposes);

        /// <summary>The token already used and not yet expired, or null. Only whoever holds the link can ask.</summary>
        Task<AccountToken?> FindSpentAsync(string token, string purpose);

        /// <summary>Marks it used. False when another request was first.</summary>
        Task<bool> UseAsync(AccountToken token);

        /// <summary>A link sent in the last 10 minutes that still works. Sending another would cancel it and fill the mailbox.</summary>
        Task<bool> WasSentRecentlyAsync(Guid accountId, string purpose);
    }

    public class AccountTokenService : IAccountTokenService
    {
        public static readonly TimeSpan Recent = TimeSpan.FromMinutes(10);

        private static readonly Dictionary<string, TimeSpan> Lifetimes = new()
        {
            [TokenPurpose.Verify] = TimeSpan.FromHours(24),
            [TokenPurpose.Reset] = TimeSpan.FromMinutes(30),
            [TokenPurpose.Create] = TimeSpan.FromHours(24),
            [TokenPurpose.SecondStep] = TimeSpan.FromMinutes(5),
        };

        private readonly ShiftWorkContext _db;
        private readonly TimeProvider _clock;

        public AccountTokenService(ShiftWorkContext db, TimeProvider clock)
        {
            _db = db;
            _clock = clock;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;

        public async Task<string> CreateAsync(Guid accountId, string purpose, string? data = null)
        {
            _db.AccountTokens.RemoveRange(await _db.AccountTokens.Where(t => t.AccountId == accountId && t.Purpose == purpose).ToListAsync());
            var (token, hash) = SecretToken.Create();
            _db.AccountTokens.Add(new AccountToken { AccountId = accountId, Purpose = purpose, Hash = hash, Data = data, CreatedAt = Now, ExpiresAt = Now + Lifetimes[purpose] });
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException ex) when (ex.Entries.All(e => e.Entity is AccountToken && e.State == EntityState.Deleted))
            {
                // Another request asked at the same moment and already removed the earlier ones.
                foreach (var entry in _db.ChangeTracker.Entries<AccountToken>().Where(e => e.State == EntityState.Deleted).ToList()) entry.State = EntityState.Detached;
                await _db.SaveChangesAsync();
            }
            return token;
        }

        public async Task<AccountToken?> FindAsync(string token, params string[] purposes)
        {
            if (string.IsNullOrEmpty(token)) return null;
            var hash = SecretToken.Hash(token);
            var now = Now;
            return await _db.AccountTokens.Include(t => t.Account)
                .FirstOrDefaultAsync(t => t.Hash == hash && purposes.Contains(t.Purpose) && t.UsedAt == null && t.ExpiresAt > now);
        }

        public async Task<AccountToken?> FindSpentAsync(string token, string purpose)
        {
            if (string.IsNullOrEmpty(token)) return null;
            var hash = SecretToken.Hash(token);
            var now = Now;
            return await _db.AccountTokens.Include(t => t.Account)
                .FirstOrDefaultAsync(t => t.Hash == hash && t.Purpose == purpose && t.UsedAt != null && t.ExpiresAt > now);
        }

        public async Task<bool> UseAsync(AccountToken token)
        {
            token.UsedAt = Now;
            try
            {
                await _db.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.Entry(token).State = EntityState.Detached;
                return false;
            }
        }

        public Task<bool> WasSentRecentlyAsync(Guid accountId, string purpose)
        {
            var since = Now - Recent;
            return _db.AccountTokens.AnyAsync(t => t.AccountId == accountId && t.Purpose == purpose && t.UsedAt == null && t.CreatedAt > since);
        }
    }
}
