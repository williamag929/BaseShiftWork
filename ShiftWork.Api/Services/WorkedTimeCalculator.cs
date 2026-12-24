using System;
using System.Collections.Generic;
using System.Linq;

namespace ShiftWork.Api.Services
{
    public enum WorkedShiftState { Complete, Open, MissingClockOut, MissingClockIn }

    public record Punch(Guid Id, int PersonId, string Type, DateTime AtUtc, int? LocationId, bool AutoClockOut, bool Manual)
    {
        /// <summary>The break of the shift, written on its clock-out by whoever corrected it.</summary>
        public int? BreakMinutes { get; init; }
    }

    public record WorkedShift(
        int PersonId, DateOnly Day, DateTime? InUtc, DateTime? OutUtc, int? LocationId,
        int WorkedMinutes, int BreakMinutes, bool BreakAutoDeducted, bool AutoClockOut, bool Manual,
        WorkedShiftState State)
    {
        public Guid? ClockInId { get; init; }
        public Guid? ClockOutId { get; init; }
        /// <summary>Nobody clocked or typed a break, so the company's rule says what it is, if anything.</summary>
        public bool BreakFromRule { get; init; }
    }

    /// <summary>The company's automatic break on one local day.</summary>
    /// <param name="OnceADay">Taken once from all the day's shifts together, and not from each.</param>
    /// <param name="MinHours">The break never leaves the day, or the shift, shorter than this. 0 = no limit.</param>
    public record BreakRule(int Minutes, bool OnceADay, decimal MinHours)
    {
        public static BreakRule EveryShift(int minutes) => new(minutes, false, 0);

        /// <summary>A shift can lose less than the minutes, or none, because of how long it or its day is.</summary>
        public bool DependsOnHours => Minutes > 0 && (OnceADay || MinHours > 0);
    }

    /// <summary>
    /// Turns punches into shifts. Timesheets, daily reports, Procore and analytics all use this,
    /// so the same punches always give the same hours. No database and no clock access.
    /// </summary>
    public static class WorkedTimeCalculator
    {
        public static readonly TimeSpan MaxShift = TimeSpan.FromHours(24);

        public static IReadOnlyList<WorkedShift> Calculate(
            IEnumerable<Punch> punches, Func<int?, TimeZoneInfo> zoneForLocation,
            int autoDeductBreakMinutes, TimeSpan openLimit, DateTime nowUtc) =>
            Calculate(punches, zoneForLocation, _ => BreakRule.EveryShift(autoDeductBreakMinutes), openLimit, nowUtc);

        public static IReadOnlyList<WorkedShift> Calculate(
            IEnumerable<Punch> punches, Func<int?, TimeZoneInfo> zoneForLocation,
            Func<DateOnly, BreakRule> breakRuleFor, TimeSpan openLimit, DateTime nowUtc)
        {
            var result = new List<WorkedShift>();
            foreach (var person in punches.GroupBy(p => p.PersonId))
            {
                var ordered = person
                    .Select(p => p with { Type = PunchTypes.Normalize(p.Type) ?? string.Empty, AtUtc = AsUtc(p.AtUtc) })
                    .OrderBy(p => p.AtUtc)
                    .ThenBy(p => p.Type == PunchTypes.ClockOut ? 0 : 1)
                    .ToList();

                Punch? started = null;
                foreach (var punch in ordered)
                {
                    if (punch.Type == PunchTypes.ClockIn)
                    {
                        if (started != null) result.Add(Unfinished(started, WorkedShiftState.MissingClockOut, zoneForLocation));
                        started = punch;
                    }
                    else if (punch.Type == PunchTypes.ClockOut)
                    {
                        if (started != null && punch.AtUtc - started.AtUtc <= MaxShift)
                        {
                            result.Add(Complete(started, punch, ordered, zoneForLocation));
                        }
                        else
                        {
                            if (started != null) result.Add(Unfinished(started, WorkedShiftState.MissingClockOut, zoneForLocation));
                            result.Add(Unfinished(punch, WorkedShiftState.MissingClockIn, zoneForLocation));
                        }
                        started = null;
                    }
                }

                if (started != null)
                {
                    var state = AsUtc(nowUtc) - started.AtUtc < openLimit ? WorkedShiftState.Open : WorkedShiftState.MissingClockOut;
                    result.Add(Unfinished(started, state, zoneForLocation));
                }
            }

            return ApplyBreakRule(result, breakRuleFor).OrderBy(s => s.InUtc ?? s.OutUtc).ThenBy(s => s.PersonId).ToList();
        }

        /// <summary>
        /// Takes the automatic break from the finished shifts the rule decides. The shifts given must be every shift of
        /// each person and day among them, because a once-a-day rule looks at all of them together.
        /// </summary>
        public static IEnumerable<WorkedShift> ApplyBreakRule(IEnumerable<WorkedShift> shifts, Func<DateOnly, BreakRule> breakRuleFor)
        {
            foreach (var day in shifts.GroupBy(s => (s.PersonId, s.Day)))
            {
                var rule = breakRuleFor(day.Key.Day);
                var finished = day.Where(s => s.State == WorkedShiftState.Complete).ToList();
                var dayMinutes = finished.Sum(Elapsed);
                // The longest one, and of two as long the first.
                var carrier = finished.OrderByDescending(Elapsed).ThenBy(s => s.InUtc).FirstOrDefault();
                var takenElsewhere = finished.Any(s => !s.BreakFromRule);

                foreach (var shift in day)
                {
                    if (shift.State != WorkedShiftState.Complete || !shift.BreakFromRule)
                    {
                        yield return shift;
                        continue;
                    }
                    var elapsed = Elapsed(shift);
                    var applies = !rule.OnceADay || (!takenElsewhere && ReferenceEquals(shift, carrier));
                    var above = (rule.OnceADay ? dayMinutes : elapsed) - (int)Math.Ceiling(rule.MinHours * 60);
                    var allowed = rule.MinHours > 0 ? Math.Min(rule.Minutes, above) : rule.Minutes;
                    var breakMinutes = applies ? Math.Clamp(allowed, 0, elapsed) : 0;
                    yield return shift with
                    {
                        WorkedMinutes = elapsed - breakMinutes, BreakMinutes = breakMinutes, BreakAutoDeducted = breakMinutes > 0,
                    };
                }
            }
        }

        private static int Elapsed(WorkedShift shift) => Math.Max(0, Minutes(shift.OutUtc!.Value - shift.InUtc!.Value));

        private static WorkedShift Complete(Punch clockIn, Punch clockOut, List<Punch> ordered, Func<int?, TimeZoneInfo> zoneForLocation)
        {
            var elapsed = Minutes(clockOut.AtUtc - clockIn.AtUtc);
            var recorded = RecordedBreak(ordered, clockIn.AtUtc, clockOut.AtUtc);
            var corrected = clockOut.BreakMinutes;
            var breakMinutes = Math.Min(elapsed, corrected ?? (recorded.HasValue ? Minutes(recorded.Value) : 0));
            var locationId = clockIn.LocationId ?? clockOut.LocationId;

            return new WorkedShift(
                clockIn.PersonId, LocalDay(clockIn.AtUtc, zoneForLocation(locationId)), clockIn.AtUtc, clockOut.AtUtc, locationId,
                elapsed - breakMinutes, breakMinutes, false,
                clockOut.AutoClockOut, clockIn.Manual || clockOut.Manual, WorkedShiftState.Complete)
            {
                ClockInId = clockIn.Id, ClockOutId = clockOut.Id, BreakFromRule = corrected == null && recorded == null
            };
        }

        private static WorkedShift Unfinished(Punch punch, WorkedShiftState state, Func<int?, TimeZoneInfo> zoneForLocation)
        {
            var isOut = state == WorkedShiftState.MissingClockIn;
            return new WorkedShift(
                punch.PersonId, LocalDay(punch.AtUtc, zoneForLocation(punch.LocationId)),
                isOut ? null : punch.AtUtc, isOut ? punch.AtUtc : null, punch.LocationId,
                0, 0, false, punch.AutoClockOut, punch.Manual, state)
            {
                ClockInId = isOut ? null : punch.Id, ClockOutId = isOut ? punch.Id : null
            };
        }

        private static TimeSpan? RecordedBreak(List<Punch> ordered, DateTime from, DateTime to)
        {
            TimeSpan? total = null;
            DateTime? breakStart = null;
            foreach (var punch in ordered.Where(p => p.AtUtc >= from && p.AtUtc <= to))
            {
                if (punch.Type == PunchTypes.BreakStart)
                {
                    breakStart = punch.AtUtc;
                }
                else if (punch.Type == PunchTypes.BreakEnd && breakStart != null)
                {
                    total = (total ?? TimeSpan.Zero) + (punch.AtUtc - breakStart.Value);
                    breakStart = null;
                }
            }
            return total;
        }

        private static int Minutes(TimeSpan span) => (int)Math.Round(span.TotalMinutes, MidpointRounding.AwayFromZero);

        private static DateOnly LocalDay(DateTime utc, TimeZoneInfo zone) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));

        // SQL Server returns these instants with Kind=Unspecified.
        private static DateTime AsUtc(DateTime value) =>
            value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}
