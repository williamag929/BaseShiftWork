using ShiftWork.Api.DTOs;
using System.Text.Json;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    /// <summary>What phones and tablets share when they record a punch.</summary>
    public static class DevicePunches
    {
        /// <summary>Two clock punches of one kind closer than this are one tap.</summary>
        public static readonly TimeSpan SameTap = TimeSpan.FromSeconds(60);

        /// <summary>In place of a tablet's id on a punch from a phone that is held for the office.</summary>
        public const string PhoneSource = "phone";

        /// <summary>Held rows one person can add in a day, on any route. Past it the device keeps the punch and tries later.</summary>
        public const int MaxHeldPerDay = 100;

        /// <summary>Said in EventObject when the time was moved because the phone's clock was wrong.</summary>
        public static string? ClockNote(TimeSpan correction) =>
            correction == TimeSpan.Zero ? null : $"{{\"clockCorrectedSeconds\":{(long)correction.TotalSeconds}}}";

        /// <summary>
        /// One person's punches are recorded one at a time, or requests sent at once would each find nothing and all
        /// be stored. Null when the caller already holds it or the database has no locks; otherwise commit it.
        /// </summary>
        public static Task<IDbContextTransaction?> LockAsync(ShiftWorkContext context, string companyId, int personId) =>
            LockAsync(context, $"punch|{companyId}|{personId}");

        /// <summary>The same for anything else that must be written once.</summary>
        public static async Task<IDbContextTransaction?> LockAsync(ShiftWorkContext context, string key)
        {
            if (!context.Database.IsNpgsql() || context.Database.CurrentTransaction != null) return null;
            var transaction = await context.Database.BeginTransactionAsync();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
            return transaction;
        }

        /// <summary>The punch already stored for this same tap, if there is one.</summary>
        public static async Task<ShiftEvent?> FindSameAsync(ShiftWorkContext context, string companyId, int personId, string? type, DateTime at)
        {
            var from = at - SameTap;
            var to = at + SameTap;
            var near = await context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventDate > from && e.EventDate < to
                            && PunchTypes.StoredVariants.Contains(e.EventType))
                .ToListAsync();
            // The closest one decides, so in, out and in again within a minute stay three punches.
            var closest = near
                .Where(e => PunchTypes.Normalize(e.EventType) is PunchTypes.ClockIn or PunchTypes.ClockOut)
                .OrderBy(e => (e.EventDate - at).Duration())
                .FirstOrDefault();
            return closest != null && PunchTypes.Normalize(closest.EventType) == type ? closest : null;
        }

        /// <summary>Keeps a punch that is not counted, for the office to look at.</summary>
        public static Task<bool> IsInactiveAsync(ShiftWorkContext context, string companyId, int personId) =>
            context.Persons.AnyAsync(p => p.PersonId == personId && p.CompanyId == companyId && p.Status == "Inactive");

        public static async Task<bool> HoldForOfficeAsync(ShiftWorkContext context, KioskRefusedPunch punch)
        {
            if (await context.KioskRefusedPunches.AnyAsync(r => r.CompanyId == punch.CompanyId && r.EventLogId == punch.EventLogId)) return true;
            if (!await RoomToHoldAsync(context, punch.CompanyId, punch.PersonId)) return false;
            context.KioskRefusedPunches.Add(punch);
            await context.SaveChangesAsync();
            return true;
        }

        /// <summary>
        /// Answers given after a punch was already held: the phone sends the punch again with them. The first ones stay.
        /// </summary>
        public static async Task KeepAnswersAsync(ShiftWorkContext context, KioskRefusedPunch held, int personId, IReadOnlyCollection<KioskAnswerRequest>? answers)
        {
            if (answers is not { Count: > 0 } || held.PersonId != personId || held.AnswersJson != null) return;
            held.AnswersJson = JsonSerializer.Serialize(answers);
            await context.SaveChangesAsync();
        }

        public static async Task<bool> RoomToHoldAsync(ShiftWorkContext context, string companyId, int personId)
        {
            var since = DateTime.UtcNow.AddDays(-1);
            return await context.KioskRefusedPunches.CountAsync(r =>
                r.CompanyId == companyId && r.PersonId == personId && r.RecordedAt > since) < MaxHeldPerDay;
        }

        public static string? Cut(string? text, int length) => text?.Length > length ? text[..length] : text;
    }
}
