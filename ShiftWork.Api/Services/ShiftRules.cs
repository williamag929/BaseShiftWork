using System;
using System.Collections.Generic;
using System.Linq;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <summary>One stretch of work, in wall-clock digits.</summary>
    public readonly record struct WorkSpan(DateTime Start, DateTime End)
    {
        /// <summary>The web grid saves a night shift with both times on the same date.</summary>
        public static WorkSpan Of(DateTime start, DateTime end) => new(start, end <= start ? end.AddDays(1) : end);

        public decimal Hours => (decimal)(End - Start).TotalMinutes / 60m;

        public bool Overlaps(WorkSpan other) => Start < other.End && End > other.Start;
    }

    public sealed record RuleBreaks(bool Overlap, bool Rest, bool DailyMax, decimal WeekHours, bool Consecutive);

    /// <summary>The company's working-time rules, the same for a check and for a save.</summary>
    public static class ShiftRules
    {
        public static RuleBreaks Evaluate(CompanySettings settings, WorkSpan shift, IReadOnlyCollection<WorkSpan> others)
        {
            // Back to back is one longer day, not a short rest.
            bool TooClose(TimeSpan gap) => settings.MinimumHoursBetweenShifts is { } hours && gap > TimeSpan.Zero && gap < TimeSpan.FromHours((double)hours);
            var rest = others.Any(o => TooClose(shift.Start - o.End) || TooClose(o.Start - shift.End));

            var day = shift.Start.Date;
            var daily = settings.MaximumDailyHours is { } most
                && others.Where(o => o.Start.Date == day).Sum(o => o.Hours) + shift.Hours > most;

            var (weekStart, weekEnd) = Week(settings, day);
            var week = others.Where(o => o.Start >= weekStart && o.Start < weekEnd).Sum(o => o.Hours) + shift.Hours;

            var consecutive = false;
            if (settings.MaximumConsecutiveWorkDays is { } days)
            {
                var worked = others.Select(o => o.Start.Date).ToHashSet();
                var before = 0;
                while (before < days && worked.Contains(day.AddDays(-before - 1))) before++;
                consecutive = before + 1 > days;
            }

            return new RuleBreaks(others.Any(shift.Overlaps), rest, daily, Math.Round(week, 2), consecutive);
        }

        public static (DateTime Start, DateTime End) Week(CompanySettings settings, DateTime day)
        {
            var first = string.Equals(settings.FirstDayOfWeek, "Monday", StringComparison.OrdinalIgnoreCase) ? DayOfWeek.Monday : DayOfWeek.Sunday;
            var start = day.Date.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7));
            return (start, start.AddDays(7));
        }

        /// <summary>The saved days that can bear on a shift starting between two days.</summary>
        public static (DateTime From, DateTime To) Around(CompanySettings settings, DateTime firstStart, DateTime lastEnd)
        {
            var back = Week(settings, firstStart).Start;
            var run = firstStart.Date.AddDays(-(settings.MaximumConsecutiveWorkDays ?? 0));
            var ahead = lastEnd.AddHours((double)(settings.MinimumHoursBetweenShifts ?? 0));
            var week = Week(settings, lastEnd).End;
            return ((run < back ? run : back).AddDays(-2), (ahead > week ? ahead : week).AddDays(1));
        }
    }
}
