using System;
using System.Collections.Generic;
using System.Linq;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <param name="FirstDay">The day the work week starts.</param>
    /// <param name="DailyMinutes">Minutes in a day before overtime. 0 = no daily limit.</param>
    /// <param name="WeeklyMinutes">Minutes in a work week before overtime. 0 = no weekly limit.</param>
    public record OvertimeRule(DayOfWeek FirstDay, int DailyMinutes, int WeeklyMinutes)
    {
        public static OvertimeRule For(CompanySettings settings) => new(FirstDayOf(settings.FirstDayOfWeek),
            (int)Math.Round(settings.DailyOvertimeThreshold * 60), (int)Math.Round(settings.WeeklyOvertimeThreshold * 60));

        public static DayOfWeek FirstDayOf(string? name) => name == "Monday" ? DayOfWeek.Monday : DayOfWeek.Sunday;

        public DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek - (int)FirstDay + 7) % 7));
    }

    /// <summary>Which worked minutes are overtime. No database and no clock access.</summary>
    public static class OvertimeCalculator
    {
        /// <summary>
        /// The overtime minutes of each shift. Hours are used up in the order they were worked, at every site,
        /// so the shifts must include the whole week up to the last day of interest. A minute already
        /// counted as daily overtime does not count again toward the week. A shift past midnight belongs whole
        /// to the day it started, as everywhere else in timesheets.
        /// </summary>
        public static IReadOnlyDictionary<WorkedShift, int> Calculate(IEnumerable<WorkedShift> shifts, OvertimeRule rule)
        {
            var overtime = new Dictionary<WorkedShift, int>(ReferenceEqualityComparer.Instance);
            foreach (var week in shifts.GroupBy(s => (s.PersonId, Week: rule.WeekStart(s.Day))))
            {
                var worked = new Dictionary<DateOnly, int>();
                var regularInWeek = 0;
                foreach (var shift in week.OrderBy(s => s.InUtc ?? s.OutUtc))
                {
                    var before = worked.GetValueOrDefault(shift.Day);
                    worked[shift.Day] = before + shift.WorkedMinutes;

                    var daily = Over(before, shift.WorkedMinutes, rule.DailyMinutes);
                    var rest = shift.WorkedMinutes - daily;
                    var weekly = Over(regularInWeek, rest, rule.WeeklyMinutes);
                    regularInWeek += rest - weekly;
                    overtime[shift] = daily + weekly;
                }
            }
            return overtime;
        }

        private static int Over(int before, int added, int limit) =>
            limit <= 0 ? 0 : Math.Clamp(before + added - limit, 0, added);
    }
}
