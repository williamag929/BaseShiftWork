using System;
using System.Threading.Tasks;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <summary>What may not be done to a shift, the same by whatever route it is written.</summary>
    public static class ShiftChangeRules
    {
        public const string ShiftWorked = "shift_worked";
        public const string SeatMustBeFilled = "seat_must_be_filled";

        public static string Message(string code) => code == ShiftWorked
            ? "This shift has ended or has punches. It cannot be moved, given away or removed."
            : "This seat must be filled. Give the shift to somebody else.";

        /// <summary>A part of a shift as the rules read it.</summary>
        public static Schedule AsShift(ScheduleShift part) => new()
        {
            CompanyId = part.CompanyId, PersonId = part.PersonId.ToString(), LocationId = part.LocationId,
            StartDate = part.StartDate, EndDate = part.EndDate, Status = part.Status,
        };

        /// <param name="stored">What is saved now; null for a new shift.</param>
        /// <param name="incoming">What it would become; null when it is removed.</param>
        public static async Task<string?> RefusalAsync(ISeatRuleService seats, IShiftLockService locks, string companyId, Schedule? stored, Schedule? incoming)
        {
            if (stored != null && (incoming == null || !KeepsWhatWasWorked(stored, incoming)) && await locks.IsClosedAsync(companyId, stored))
                return ShiftWorked;
            return await LeavesAnEmptySeatAsync(seats, companyId, stored, incoming) ? SeatMustBeFilled : null;
        }

        private static async Task<bool> LeavesAnEmptySeatAsync(ISeatRuleService seats, string companyId, Schedule? stored, Schedule? incoming)
        {
            // Judged by what is saved: the new row could name another site, day or state and look harmless.
            if (stored != null && await seats.MustBeRefilledAsync(companyId, stored))
            {
                if (incoming == null) return true;
                var samePlace = ShiftSnapshot.IsVisible(incoming.Status) && incoming.LocationId == stored.LocationId && SameTimes(stored, incoming);
                return !samePlace || (incoming.PersonId != stored.PersonId && await seats.CannotFillAsync(companyId, incoming));
            }
            return incoming != null && ShiftSnapshot.IsVisible(incoming.Status) && await seats.MustBeRefilledAsync(companyId, incoming);
        }

        private static bool SameTimes(Schedule a, Schedule b) =>
            WorkSpan.Of(a.StartDate, a.EndDate) == WorkSpan.Of(b.StartDate, b.EndDate);

        /// <summary>Whether a worked shift stays with the same person, place and time, and in sight if it was.</summary>
        private static bool KeepsWhatWasWorked(Schedule stored, Schedule incoming) =>
            incoming.PersonId == stored.PersonId && incoming.LocationId == stored.LocationId && SameTimes(stored, incoming)
            && !string.Equals(incoming.Status, "void", StringComparison.OrdinalIgnoreCase)
            && (ShiftSnapshot.IsVisible(incoming.Status) || !ShiftSnapshot.IsVisible(stored.Status));
    }
}
