using System;

namespace ShiftWork.Api.Services
{
    /// <summary>First and last day of a pay period, both included.</summary>
    public record PayPeriod(DateOnly Start, DateOnly End)
    {
        /// <param name="kind">Weekly, BiWeekly, SemiMonthly or Monthly.</param>
        /// <param name="anchor">A day on which some two-week period started. Without it, periods are counted from January 2026.</param>
        public static PayPeriod Containing(DateOnly day, string? kind, DayOfWeek firstDay, DateOnly? anchor)
        {
            switch (kind)
            {
                case "Monthly":
                    var month = new DateOnly(day.Year, day.Month, 1);
                    return new PayPeriod(month, month.AddMonths(1).AddDays(-1));
                case "SemiMonthly":
                    var first = new DateOnly(day.Year, day.Month, 1);
                    return day.Day <= 15 ? new PayPeriod(first, first.AddDays(14)) : new PayPeriod(first.AddDays(15), first.AddMonths(1).AddDays(-1));
                case "Weekly":
                    return Days(day, new DateOnly(2026, 1, 4).AddDays((int)firstDay), 7);
                default:
                    return Days(day, anchor ?? new DateOnly(2026, 1, 4).AddDays((int)firstDay), 14);
            }
        }

        public PayPeriod Previous(string? kind, DayOfWeek firstDay, DateOnly? anchor) =>
            Containing(Start.AddDays(-1), kind, firstDay, anchor);

        private static PayPeriod Days(DateOnly day, DateOnly anchor, int length)
        {
            var offset = ((day.DayNumber - anchor.DayNumber) % length + length) % length;
            var start = day.AddDays(-offset);
            return new PayPeriod(start, start.AddDays(length - 1));
        }
    }
}
