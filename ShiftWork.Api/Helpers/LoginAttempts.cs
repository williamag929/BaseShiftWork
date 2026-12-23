using System;
using Microsoft.Extensions.Caching.Memory;

namespace ShiftWork.Api.Helpers
{
    /// <summary>
    /// Slows down password guessing. Counted per email and not per address, because behind a proxy
    /// every client can share one address.
    /// </summary>
    public class LoginAttempts
    {
        public const int Limit = 10;
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

        private readonly IMemoryCache _cache;
        public LoginAttempts(IMemoryCache cache) => _cache = cache;

        public bool IsBlocked(string email) => _cache.TryGetValue(Key(email), out int failures) && failures >= Limit;

        public void Failed(string email)
        {
            var failures = _cache.TryGetValue(Key(email), out int count) ? count + 1 : 1;
            _cache.Set(Key(email), failures, Window);
        }

        /// <summary>Counts a try before it is checked, so that tries sent at once can't all pass the limit.</summary>
        public bool TryReserve(string key)
        {
            lock (_cache)
            {
                if (IsBlocked(key)) return false;
                Failed(key);
                return true;
            }
        }

        public void Succeeded(string email) => _cache.Remove(Key(email));

        private static string Key(string email) => $"login-failures:{email.Trim().ToLowerInvariant()}";
    }
}
