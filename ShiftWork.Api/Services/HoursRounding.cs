using System.Collections.Generic;
using System.Linq;

namespace ShiftWork.Api.Services
{
    /// <summary>Minutes as hours with two decimals, so that the parts add up to the rounded whole.</summary>
    public static class HoursRounding
    {
        public static decimal Of(int minutes) => Hundredths(minutes) / 100m;

        // 100 / 60 = 5 / 3, so there is never a half to decide.
        private static int Hundredths(int minutes) => (minutes * 5 + 1) / 3;

        /// <summary>Each part rounded down, and the hundredths still missing to the parts that lost most (the first ones on a tie).</summary>
        public static decimal[] Split(IReadOnlyList<int> minutes)
        {
            var parts = minutes.Select(m => m * 5 / 3).ToArray();
            var missing = Hundredths(minutes.Sum()) - parts.Sum();
            foreach (var i in Enumerable.Range(0, parts.Length).OrderByDescending(i => minutes[i] * 5 % 3).Take(missing))
                parts[i]++;
            return parts.Select(p => p / 100m).ToArray();
        }
    }
}
