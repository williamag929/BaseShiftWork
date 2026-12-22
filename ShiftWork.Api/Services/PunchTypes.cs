namespace ShiftWork.Api.Services
{
    /// <summary>
    /// The one spelling of punch types that is stored. Older rows and some clients use other
    /// spellings (ClockIn, clock_in, startBreak), so every reader goes through Normalize.
    /// </summary>
    public static class PunchTypes
    {
        public const string ClockIn = "clockin";
        public const string ClockOut = "clockout";
        public const string BreakStart = "break_start";
        public const string BreakEnd = "break_end";

        /// <summary>Every spelling found in stored rows, for database filters.</summary>
        public static readonly string[] StoredVariants =
        {
            "clockin", "clock_in", "ClockIn",
            "clockout", "clock_out", "ClockOut",
            "break_start", "startBreak",
            "break_end", "endBreak",
        };

        public static string? Normalize(string? raw) =>
            raw?.Trim().Replace("_", string.Empty).ToLowerInvariant() switch
            {
                "clockin" => ClockIn,
                "clockout" => ClockOut,
                "breakstart" or "startbreak" => BreakStart,
                "breakend" or "endbreak" => BreakEnd,
                _ => raw,
            };
    }
}
