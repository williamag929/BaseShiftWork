using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public interface IAccountSessionService
    {
        Task<SessionTokens> StartAsync(Account account, string client, string? device, bool remember);

        /// <summary>A session for installed phone apps that keep one long token and can't renew it.</summary>
        Task<Guid> StartForOldPhoneAsync(Guid accountId, int days);
        /// <summary>A web token only counts in the cookie and a phone token only in the body, so one can't be used as the other.</summary>
        Task<SessionTokens?> RenewAsync(string renewalToken, bool fromCookie);
        Task<bool> IsOpenAsync(Guid sessionId);
        Task<bool> EndAsync(Guid accountId, Guid sessionId, string reason);
        Task EndAllAsync(Guid accountId, string reason, Guid? except = null);
        Task<IReadOnlyList<SessionDto>> ListAsync(Guid accountId, Guid? current);
    }

    public class AccountSessionService : IAccountSessionService
    {
        // Only bounds the rows: a phone on a slow network retries for a long time, and a copied token shows by itself.
        private const int MaximumRetries = 100;
        private static readonly TimeSpan OpenCache = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan OldTokens = TimeSpan.FromDays(7);

        private readonly ShiftWorkContext _db;
        private readonly TimeProvider _clock;
        private readonly IMemoryCache _cache;
        private readonly SigningKeys _keys;
        private readonly IAccountEmails _emails;

        public AccountSessionService(ShiftWorkContext db, TimeProvider clock, IMemoryCache cache, SigningKeys keys, IAccountEmails emails)
        {
            _db = db;
            _clock = clock;
            _cache = cache;
            _keys = keys;
            _emails = emails;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;

        private static TimeSpan LifetimeOf(string client, bool remember) =>
            client != AccountClients.Web ? TimeSpan.FromDays(60) : remember ? TimeSpan.FromDays(30) : TimeSpan.FromHours(12);

        public async Task<SessionTokens> StartAsync(Account account, string client, string? device, bool remember)
        {
            client = client == AccountClients.Web ? AccountClients.Web : AccountClients.Phone;
            var session = New(account.Id, client, LifetimeOf(client, remember));
            session.Device = Limit(device);
            session.Remember = remember;
            return await IssueAsync(session, parentId: null);
        }

        public async Task<Guid> StartForOldPhoneAsync(Guid accountId, int days)
        {
            var session = New(accountId, AccountClients.OldPhone, TimeSpan.FromDays(days));
            await _db.SaveChangesAsync();
            return session.SessionId;
        }

        private AccountSession New(Guid accountId, string client, TimeSpan lifetime)
        {
            var session = new AccountSession { SessionId = Guid.NewGuid(), AccountId = accountId, Client = client, CreatedAt = Now, LastUsedAt = Now, ExpiresAt = Now + lifetime };
            _db.AccountSessions.Add(session);
            return session;
        }

        public async Task<SessionTokens?> RenewAsync(string renewalToken, bool fromCookie)
        {
            if (string.IsNullOrEmpty(renewalToken)) return null;
            var hash = SecretToken.Hash(renewalToken);
            try
            {
                return await TryRenewAsync(hash, fromCookie);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Two requests used the same token at once. The second now sees it as used and gets a brother.
                _db.ChangeTracker.Clear();
                return await TryRenewAsync(hash, fromCookie);
            }
        }

        /// <summary>
        /// Every use creates a child. A used token whose children were never used means the answer was lost on
        /// the way, so it may try again. If one of its children, or a brother, was used, somebody copied it.
        /// </summary>
        private async Task<SessionTokens?> TryRenewAsync(string hash, bool fromCookie)
        {
            var token = await _db.AccountSessionTokens.Include(t => t.Session).FirstOrDefaultAsync(t => t.Hash == hash);
            if (token == null || token.Session.EndedAt != null || token.Session.ExpiresAt <= Now) return null;
            if ((token.Session.Client == AccountClients.Web) != fromCookie) return null;

            var copied = false;
            if (token.UsedAt == null)
            {
                copied = token.ParentId != null &&
                    await _db.AccountSessionTokens.AnyAsync(t => t.ParentId == token.ParentId && t.Id != token.Id && t.UsedAt != null);
                token.UsedAt = Now;
            }
            else
            {
                var children = await _db.AccountSessionTokens.Where(t => t.ParentId == token.Id).Select(t => t.UsedAt).ToListAsync();
                copied = children.Any(used => used != null) || children.Count >= MaximumRetries;
            }

            var session = token.Session;
            if (copied)
            {
                await EndAsync(session.AccountId, session.SessionId, "reused");
                var owner = await _db.Users.FindAsync(session.AccountId);
                _emails.Queue(AccountEmailKind.SessionReused, owner!);
                return null;
            }

            session.LastUsedAt = Now;
            // A browser that wasn't asked to remember ends 12 hours after signing in, in use or not.
            if (session.Client != AccountClients.Web || session.Remember) session.ExpiresAt = Now + LifetimeOf(session.Client, session.Remember);
            // A used token stays while a brother of it was never used: it is what shows that one of them was copied.
            var limit = Now - OldTokens;
            _db.AccountSessionTokens.RemoveRange(await _db.AccountSessionTokens
                .Where(t => t.SessionId == session.SessionId && t.Id != token.Id && t.UsedAt != null && t.CreatedAt < limit &&
                    !_db.AccountSessionTokens.Any(b => t.ParentId != null && b.ParentId == t.ParentId && b.UsedAt == null)).ToListAsync());
            return await IssueAsync(session, token.Id);
        }

        private async Task<SessionTokens> IssueAsync(AccountSession session, long? parentId)
        {
            var (token, hash) = SecretToken.Create();
            _db.AccountSessionTokens.Add(new AccountSessionToken { SessionId = session.SessionId, Session = session, Hash = hash, ParentId = parentId, CreatedAt = Now });
            await _db.SaveChangesAsync();
            return new SessionTokens(AccountAccessToken.Create(session.AccountId, session.SessionId, _keys, Now), Now + AccountAccessToken.Lifetime, token, session.ExpiresAt)
            {
                Client = session.Client,
                Remember = session.Remember,
            };
        }

        public async Task<bool> IsOpenAsync(Guid sessionId)
        {
            if (_cache.TryGetValue(Key(sessionId), out bool open)) return open;
            var now = Now;
            open = await _db.AccountSessions.AnyAsync(s => s.SessionId == sessionId && s.EndedAt == null && s.ExpiresAt > now);
            _cache.Set(Key(sessionId), open, OpenCache);
            return open;
        }

        public async Task<bool> EndAsync(Guid accountId, Guid sessionId, string reason)
        {
            var session = await _db.AccountSessions.FirstOrDefaultAsync(s => s.SessionId == sessionId && s.AccountId == accountId && s.EndedAt == null);
            if (session == null) return false;
            await CloseAsync(new[] { session }, reason);
            return true;
        }

        public async Task EndAllAsync(Guid accountId, string reason, Guid? except = null) =>
            await CloseAsync(await _db.AccountSessions.Where(s => s.AccountId == accountId && s.EndedAt == null && s.SessionId != except).ToListAsync(), reason);

        private async Task CloseAsync(IReadOnlyCollection<AccountSession> sessions, string reason)
        {
            foreach (var session in sessions)
            {
                session.EndedAt = Now;
                session.EndReason = reason;
            }
            await _db.SaveChangesAsync();
            foreach (var session in sessions) _cache.Set(Key(session.SessionId), false, OpenCache);
        }

        public async Task<IReadOnlyList<SessionDto>> ListAsync(Guid accountId, Guid? current)
        {
            var now = Now;
            return await _db.AccountSessions
                .Where(s => s.AccountId == accountId && s.EndedAt == null && s.ExpiresAt > now)
                .OrderByDescending(s => s.LastUsedAt)
                .Select(s => new SessionDto(s.SessionId, s.Client, s.Device, s.CreatedAt, s.LastUsedAt, s.SessionId == current))
                .ToListAsync();
        }

        private static string Key(Guid sessionId) => $"account-session:{sessionId}";
        private static string? Limit(string? text) => text is { Length: > 100 } ? text[..100] : text;
    }
}
