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
            int autoDeductBreakMinutes, TimeSpan openLimit, DateTime nowUtc)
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
                            result.Add(Complete(started, punch, ordered, zoneForLocation, autoDeductBreakMinutes));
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

            return result.OrderBy(s => s.InUtc ?? s.OutUtc).ThenBy(s => s.PersonId).ToList();
        }

        private static WorkedShift Complete(
            Punch clockIn, Punch clockOut, List<Punch> ordered, Func<int?, TimeZoneInfo> zoneForLocation, int autoDeductBreakMinutes)
        {
            var elapsed = Minutes(clockOut.AtUtc - clockIn.AtUtc);
            var recorded = RecordedBreak(ordered, clockIn.AtUtc, clockOut.AtUtc);
            var corrected = clockOut.BreakMinutes;
            var breakMinutes = Math.Min(elapsed, corrected ?? (recorded.HasValue ? Minutes(recorded.Value) : Math.Max(0, autoDeductBreakMinutes)));
            var locationId = clockIn.LocationId ?? clockOut.LocationId;

            return new WorkedShift(
                clockIn.PersonId, LocalDay(clockIn.AtUtc, zoneForLocation(locationId)), clockIn.AtUtc, clockOut.AtUtc, locationId,
                elapsed - breakMinutes, breakMinutes, corrected == null && recorded == null && breakMinutes > 0,
                clockOut.AutoClockOut, clockIn.Manual || clockOut.Manual, WorkedShiftState.Complete)
            {
                ClockInId = clockIn.Id, ClockOutId = clockOut.Id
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
