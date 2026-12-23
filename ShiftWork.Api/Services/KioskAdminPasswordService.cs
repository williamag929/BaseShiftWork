using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services.Accounts;

namespace ShiftWork.Api.Services
{
    public enum KioskAdminCheck { Ok, Wrong, NotSet, TooMany }

    public interface IKioskAdminPasswordService
    {
        /// <param name="guesser">Who is trying, so that wrong tries slow down only them.</param>
        Task<KioskAdminCheck> CheckAsync(string companyId, string password, string guesser);
        bool IsSet(string? hash);
        bool IsAcceptable(string password);
        string Hash(string password);
    }

    /// <summary>The password of the admin menu on a company's tablets. Only the hash the company set opens it.</summary>
    public class KioskAdminPasswordService : IKioskAdminPasswordService
    {
        public const int MinimumLength = 6;
        // Companies that still have this one stored count as having none, and it can't be chosen again.
        private const string NoLongerAccepted = "admin123";
        // Settings are read far more often than a password changes, and a bcrypt is slow on purpose.
        private static readonly ConcurrentDictionary<string, bool> Retired = new();

        private readonly ShiftWorkContext _context;
        private readonly LoginAttempts _attempts;

        public KioskAdminPasswordService(ShiftWorkContext context, LoginAttempts attempts)
        {
            _context = context;
            _attempts = attempts;
        }

        public async Task<KioskAdminCheck> CheckAsync(string companyId, string password, string guesser)
        {
            var hash = await _context.CompanySettings.AsNoTracking()
                .Where(s => s.CompanyId == companyId).Select(s => s.KioskAdminPasswordHash).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(hash)) return KioskAdminCheck.NotSet;

            var key = $"kiosk-admin:{companyId}:{guesser}";
            if (!_attempts.TryReserve(key)) return KioskAdminCheck.TooMany;
            if (!IsSet(hash))
            {
                _attempts.Succeeded(key);
                return KioskAdminCheck.NotSet;
            }
            if (!Matches(password.Trim(), hash)) return KioskAdminCheck.Wrong;
            _attempts.Succeeded(key);
            return KioskAdminCheck.Ok;
        }

        public bool IsSet(string? hash) => !string.IsNullOrWhiteSpace(hash) && !Retired.GetOrAdd(hash, stored => Matches(NoLongerAccepted, stored));

        protected virtual bool Matches(string password, string hash) => BCrypt.Net.BCrypt.Verify(password, hash);

        public bool IsAcceptable(string password)
        {
            var trimmed = password.Trim();
            return trimmed.Length >= MinimumLength && !string.Equals(trimmed, NoLongerAccepted, StringComparison.OrdinalIgnoreCase) &&
                !PasswordRules.IsCommon(trimmed);
        }

        public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password.Trim());
    }
}
