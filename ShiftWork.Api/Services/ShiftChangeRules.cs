using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <summary>What may not be done to a shift, the same by whatever route it is written.</summary>
    public static class ShiftChangeRules
    {
        public const string ShiftWorked = "shift_worked";
        public const string ShiftEnded = "shift_ended";
        public const string SeatMustBeFilled = "seat_must_be_filled";
        public const string EmptyShift = "empty_shift";
        public const string ShiftHasParts = "shift_has_parts";

        public static string Message(string code) => code switch
        {
            ShiftWorked => "Somebody has punched in on this shift. Change its end time and add another shift for whoever covers the rest.",
            ShiftEnded => "This shift has ended. It can be voided or given to whoever worked it, not moved or deleted.",
            EmptyShift => "The shift starts and ends at the same time.",
            ShiftHasParts => "Parts of this shift are published or have punches, so it was not deleted. Remove those parts first, or void the shift.",
            _ => "This seat must be filled. Give the shift to somebody else.",
        };

        /// <summary>A part of a shift as the rules read it.</summary>
        public static Schedule AsShift(ScheduleShift part) => new()
        {
            CompanyId = part.CompanyId, PersonId = part.PersonId.ToString(), LocationId = part.LocationId,
            StartDate = part.StartDate, EndDate = part.EndDate, Status = part.Status,
        };

        /// <param name="stored">What is saved now; null for a new shift.</param>
        /// <param name="incoming">What it would become, with status "void" when it is voided; null when it is deleted.</param>
        public static async Task<string?> RefusalAsync(ISeatRuleService seats, IShiftLockService locks, string companyId, Schedule? stored, Schedule? incoming)
        {
            if (stored != null)
            {
                var record = await locks.RecordAsync(companyId, stored);
                // Once history, what is allowed is said here; a seat in the past cannot be filled any more.
                if (record == ShiftRecord.Punched) return KeepsWhoWhereAndStart(stored, incoming) ? null : ShiftWorked;
                if (record == ShiftRecord.Ended) return Voids(incoming) || KeepsWhereAndWhen(stored, incoming) ? null : ShiftEnded;
            }
            return await LeavesAnEmptySeatAsync(seats, companyId, stored, incoming) ? SeatMustBeFilled : null;
        }

        /// <summary>Deleting a shift takes its parts along; what a draft holds may already be in people's hands.</summary>
        public static async Task<bool> WouldTakeWorkAlongAsync(IShiftLockService locks, string companyId, Schedule shift, IEnumerable<ScheduleShift> parts)
        {
            if (ShiftSnapshot.IsVisible(shift.Status)) return false;
            foreach (var part in parts)
            {
                if (ShiftSnapshot.IsVisible(part.Status)) return true;
                var asPublished = AsShift(part);
                asPublished.Status = "published";
                if (await locks.RecordAsync(companyId, asPublished) == ShiftRecord.Punched) return true;
            }
            return false;
        }

        /// <summary>Same person, site and times: nothing the working-time rules would read differently.</summary>
        public static bool SameWork(Schedule a, Schedule b) =>
            a.PersonId == b.PersonId && a.LocationId == b.LocationId && SameTimes(a, b);

        private static bool SameTimes(Schedule a, Schedule b) =>
            WorkSpan.Of(a.StartDate, a.EndDate) == WorkSpan.Of(b.StartDate, b.EndDate);

        private static bool Voids(Schedule? incoming) => string.Equals(incoming?.Status, "void", StringComparison.OrdinalIgnoreCase);

        private static bool KeepsWhoWhereAndStart(Schedule stored, Schedule? incoming) =>
            incoming != null && ShiftSnapshot.IsVisible(incoming.Status) && incoming.PersonId == stored.PersonId
            && incoming.LocationId == stored.LocationId && incoming.StartDate == stored.StartDate;

        private static bool KeepsWhereAndWhen(Schedule stored, Schedule? incoming) =>
            incoming != null && ShiftSnapshot.IsVisible(incoming.Status) && incoming.LocationId == stored.LocationId && SameTimes(stored, incoming);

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
    }
}
