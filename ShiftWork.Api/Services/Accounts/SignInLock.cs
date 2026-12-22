using System;
using Microsoft.Extensions.Caching.Memory;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>5 wrong passwords stop sign-in for 5 minutes, then 10, 20, 40 and at most 60.</summary>
    public static class SignInLock
    {
        public const int Limit = 5;

        public static TimeSpan Duration(int round) => TimeSpan.FromMinutes(Math.Min(60, 5 * Math.Pow(2, Math.Min(round, 10))));
    }

    /// <summary>
    /// The same lock for emails without an account, so the answers don't tell which emails have one.
    /// In memory: losing it on a restart only gives a stranger five more tries at nothing.
    /// </summary>
    public class UnknownEmailLock
    {
        private record State(int Failures, int Round, DateTimeOffset? Until);

        private readonly IMemoryCache _cache;
        private readonly TimeProvider _clock;
        public UnknownEmailLock(IMemoryCache cache, TimeProvider clock)
        {
            _cache = cache;
            _clock = clock;
        }

        public bool IsLocked(string email) => _cache.TryGetValue(Key(email), out State? state) && state!.Until > _clock.GetUtcNow();

        public void Failed(string email)
        {
            var state = _cache.TryGetValue(Key(email), out State? found) ? found! : new State(0, 0, null);
            state = state.Failures + 1 >= SignInLock.Limit
                ? new State(0, state.Round + 1, _clock.GetUtcNow() + SignInLock.Duration(state.Round))
                : state with { Failures = state.Failures + 1 };
            _cache.Set(Key(email), state, TimeSpan.FromHours(3));
        }

        private static string Key(string email) => $"unknown-sign-in:{SecretToken.Hash(email.ToUpperInvariant())}";
    }
}
