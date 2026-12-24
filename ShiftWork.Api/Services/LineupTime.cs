using System;
using System.Collections.Generic;

namespace ShiftWork.Api.Services
{
    public static class LineupTime
    {
        // Old names that phones still give. A server without the old zone data (tzdata-legacy) has only the new ones.
        private static readonly Dictionary<string, string> Renamed = new()
        {
            ["Africa/Asmera"] = "Africa/Asmara", ["America/Buenos_Aires"] = "America/Argentina/Buenos_Aires",
            ["America/Catamarca"] = "America/Argentina/Catamarca", ["America/Cordoba"] = "America/Argentina/Cordoba",
            ["America/Godthab"] = "America/Nuuk", ["America/Indianapolis"] = "America/Indiana/Indianapolis",
            ["America/Jujuy"] = "America/Argentina/Jujuy", ["America/Louisville"] = "America/Kentucky/Louisville",
            ["America/Mendoza"] = "America/Argentina/Mendoza", ["Asia/Calcutta"] = "Asia/Kolkata", ["Asia/Katmandu"] = "Asia/Kathmandu",
            ["Asia/Rangoon"] = "Asia/Yangon", ["Asia/Saigon"] = "Asia/Ho_Chi_Minh", ["Atlantic/Faeroe"] = "Atlantic/Faroe",
            ["Europe/Kiev"] = "Europe/Kyiv", ["Pacific/Enderbury"] = "Pacific/Kanton", ["Pacific/Ponape"] = "Pacific/Pohnpei",
            ["Pacific/Truk"] = "Pacific/Chuuk",
        };

        public static TimeZoneInfo Resolve(string? id) => TryResolve(id, out var tz) ? tz : TimeZoneInfo.Utc;

        public static bool TryResolve(string? id, out TimeZoneInfo tz)
        {
            tz = TimeZoneInfo.Utc;
            if (string.IsNullOrWhiteSpace(id)) return false;
            return Find(id, ref tz) || (Renamed.TryGetValue(id, out var current) && Find(current, ref tz));
        }

        private static bool Find(string id, ref TimeZoneInfo tz)
        {
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(id); return true; }
            catch (TimeZoneNotFoundException) { return false; }
            catch (InvalidTimeZoneException) { return false; }
        }

        // Real instant for a local wall time in tz.
        public static DateTime ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo tz)
        {
            var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
            // Spring-forward gap: the wall time doesn't exist, so read it as one hour later.
            if (tz.IsInvalidTime(local)) local = local.AddHours(1);
            // Ambiguous (fall-back) times resolve to the standard-time instant by default; fine for scheduling.
            return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeToUtc(local, tz), DateTimeKind.Utc);
        }

        // Real instants bounding a local calendar day; use for true-UTC data such as ShiftEvent.EventDate.
        public static (DateTime StartUtc, DateTime EndUtc) DayWindowUtc(DateOnly date, TimeZoneInfo tz) =>
            (ToUtc(date, TimeOnly.MinValue, tz), ToUtc(date.AddDays(1), TimeOnly.MinValue, tz));

        // Schedule shifts are stored as floating wall-clock digits labelled Kind=Utc (web grid, kiosk and mobile all read the UTC hours as wall time).
        public static DateTime WallClock(DateOnly date, TimeOnly time) =>
            DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Utc);

        public static (DateTime Start, DateTime End) WallDayWindow(DateOnly date) =>
            (WallClock(date, TimeOnly.MinValue), WallClock(date.AddDays(1), TimeOnly.MinValue));

        public static (DateTime Start, DateTime End) WallShiftWindow(DateOnly date, TimeOnly start, TimeOnly end)
        {
            var endDate = end <= start ? date.AddDays(1) : date;
            return (WallClock(date, start), WallClock(endDate, end));
        }

        public static DateTime WallToInstantUtc(DateTime wall, TimeZoneInfo tz) =>
            ToUtc(DateOnly.FromDateTime(wall), TimeOnly.FromDateTime(wall), tz);
    }
}
