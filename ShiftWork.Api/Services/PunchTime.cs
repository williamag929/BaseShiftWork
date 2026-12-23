using System;

namespace ShiftWork.Api.Services
{
    /// <summary>The client-reported punch time window shared by kiosk and NFC punches.</summary>
    public static class PunchTime
    {
        public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan MaxPunchAge = TimeSpan.FromDays(7);

        /// <summary>A phone's clock further off than this is corrected.</summary>
        public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);

        /// <summary>After this long a punch was kept, not made just now.</summary>
        public static readonly TimeSpan KeptAfter = TimeSpan.FromMinutes(2);

        public static DateTime Utc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };

        /// <summary>
        /// What to add to a time from a phone, given what its clock said when it sent the punch. Zero when the
        /// clock is about right, or the app is too old to say.
        /// </summary>
        public static TimeSpan Correction(DateTime? sentAt, DateTime nowUtc)
        {
            if (sentAt is not { } sent) return TimeSpan.Zero;
            var off = nowUtc - Utc(sent);
            return off.Duration() > ClockTolerance ? off : TimeSpan.Zero;
        }

        /// <summary>
        /// How far to move a phone's time, and whether the punch was kept or is being made now. The phone's own clock
        /// says how long it was kept, whatever it reads; a kept punch is never moved further than that.
        /// </summary>
        public static (TimeSpan Correction, bool Kept) Read(DateTime? tapped, DateTime? sentAt, DateTime nowUtc)
        {
            if (tapped is not { } at) return (TimeSpan.Zero, false);
            if (sentAt is not { } sent) return (TimeSpan.Zero, Utc(at) < nowUtc - KeptAfter);

            var age = Utc(sent) - Utc(at);
            var kept = age > KeptAfter;
            var correction = Correction(sentAt, nowUtc);
            if (kept && correction.Duration() > age) correction = correction < TimeSpan.Zero ? -age : age;
            return (correction, kept);
        }

        public static DateTime Resolve(DateTime? requested, DateTime nowUtc)
        {
            if (!requested.HasValue) return nowUtc;

            var utc = Utc(requested.Value);

            if (utc > nowUtc + MaxClockSkew)
                throw new ArgumentException("EventDate cannot be in the future.");
            if (utc < nowUtc - MaxPunchAge)
                throw new ArgumentException("EventDate is more than 7 days old.");
            return utc;
        }
    }
}
