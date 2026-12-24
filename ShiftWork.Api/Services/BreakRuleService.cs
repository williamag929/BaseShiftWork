using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <summary>Null keeps what there is. From null = the next pay period.</summary>
    public record BreakRuleChange(int? Minutes, bool? OnceADay, decimal? MinHours, DateOnly? From);

    /// <summary>The newest rule, when it starts, the dates a change may take, and the rule in force today.</summary>
    public record BreakRuleState(int Minutes, bool OnceADay, decimal MinHours, DateOnly? From, DateOnly Earliest, DateOnly Suggested, BreakRule Today);

    public static class BreakRules
    {
        /// <summary>The rule of each local day. A company that never changed it takes its minutes from every shift.</summary>
        public static async Task<Func<DateOnly, BreakRule>> ForAsync(ShiftWorkContext context, string companyId, int settingsMinutes)
        {
            var versions = await context.BreakRuleVersions.AsNoTracking()
                .Where(v => v.CompanyId == companyId).OrderByDescending(v => v.EffectiveFrom).ToListAsync();
            var unchanged = BreakRule.EveryShift(settingsMinutes);
            return day => versions.FirstOrDefault(v => v.EffectiveFrom <= day) is { } v ? new BreakRule(v.Minutes, v.OnceADay, v.MinHours) : unchanged;
        }
    }

    public interface IBreakRuleService
    {
        /// <summary>Held until committed, so that two saves of one company's settings take turns. Null where there is no lock to take.</summary>
        Task<IDbContextTransaction?> LockAsync(string companyId);

        Task<BreakRuleState> GetAsync(CompanySettings settings);

        /// <summary>
        /// Adds the change to the context without saving. Returns the earliest day allowed when the asked one is before it.
        /// Call it while <paramref name="settings"/> still holds the stored values.
        /// </summary>
        Task<DateOnly?> ChangeAsync(CompanySettings settings, BreakRuleChange change);
    }

    public class BreakRuleService : IBreakRuleService
    {
        private readonly ShiftWorkContext _context;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly TimeProvider _time;

        public BreakRuleService(ShiftWorkContext context, ICompanyTimeZoneService companyZone, TimeProvider time)
        {
            _context = context;
            _companyZone = companyZone;
            _time = time;
        }

        public Task<IDbContextTransaction?> LockAsync(string companyId) => DevicePunches.LockAsync(_context, $"settings|{companyId}");

        public async Task<BreakRuleState> GetAsync(CompanySettings settings)
        {
            var versions = await VersionsAsync(settings.CompanyId);
            var latest = versions.LastOrDefault();
            var (today, earliest, suggested) = await DatesAsync(settings);
            var inForce = (await BreakRules.ForAsync(_context, settings.CompanyId, settings.AutoDeductBreakMinutes))(today);
            return latest == null
                ? new BreakRuleState(settings.AutoDeductBreakMinutes, false, 0, null, earliest, suggested, inForce)
                : new BreakRuleState(latest.Minutes, latest.OnceADay, latest.MinHours,
                    latest.EffectiveFrom == DateOnly.MinValue ? null : latest.EffectiveFrom, earliest, suggested, inForce);
        }

        public async Task<DateOnly?> ChangeAsync(CompanySettings settings, BreakRuleChange change)
        {
            var versions = await VersionsAsync(settings.CompanyId);
            var latest = versions.LastOrDefault()
                ?? new BreakRuleVersion { CompanyId = settings.CompanyId, EffectiveFrom = DateOnly.MinValue, Minutes = settings.AutoDeductBreakMinutes };
            var minutes = change.Minutes ?? latest.Minutes;
            var onceADay = change.OnceADay ?? latest.OnceADay;
            var minHours = change.MinHours ?? latest.MinHours;
            var same = minutes == latest.Minutes && onceADay == latest.OnceADay && minHours == latest.MinHours;
            // A date alone only moves a change that is still to come.
            var (today, earliest, suggested) = await DatesAsync(settings);
            if (same && (change.From == null || change.From == latest.EffectiveFrom || latest.EffectiveFrom < earliest)) return null;

            var from = change.From ?? suggested;
            if (from < earliest) return earliest;

            if (versions.Count == 0) _context.BreakRuleVersions.Add(latest);
            // Only what is still to come everywhere: "earliest" is past every version already in force.
            var replaced = versions.Where(v => v.EffectiveFrom != DateOnly.MinValue && v.EffectiveFrom >= earliest
                && (v.EffectiveFrom >= from || v.EffectiveFrom > today)).ToList();
            var before = versions.Except(replaced).LastOrDefault(v => v.EffectiveFrom < from) ?? latest;
            var needed = minutes != before.Minutes || onceADay != before.OnceADay || minHours != before.MinHours;

            var sameDay = replaced.FirstOrDefault(v => v.EffectiveFrom == from);
            if (needed && sameDay != null)
            {
                replaced.Remove(sameDay);
                (sameDay.Minutes, sameDay.OnceADay, sameDay.MinHours) = (minutes, onceADay, minHours);
            }
            else if (needed)
            {
                _context.BreakRuleVersions.Add(new BreakRuleVersion
                {
                    CompanyId = settings.CompanyId, EffectiveFrom = from, Minutes = minutes, OnceADay = onceADay, MinHours = minHours,
                });
            }
            _context.BreakRuleVersions.RemoveRange(replaced);
            return null;
        }

        private Task<List<BreakRuleVersion>> VersionsAsync(string companyId) =>
            _context.BreakRuleVersions.Where(v => v.CompanyId == companyId).OrderBy(v => v.EffectiveFrom).ToListAsync();

        /// <summary>
        /// A change may reach back to the start of the current pay period, but never to a day somebody has already
        /// worked or had approved: its hours would be counted again.
        /// </summary>
        private async Task<(DateOnly Today, DateOnly Earliest, DateOnly Suggested)> DatesAsync(CompanySettings settings)
        {
            var companyId = settings.CompanyId;
            var now = _time.GetUtcNow().UtcDateTime;
            var companyZone = await _companyZone.GetAsync(companyId);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, companyZone));
            var period = PayPeriod.Containing(today, settings.PayrollPeriod, OvertimeRule.FirstDayOf(settings.FirstDayOfWeek), settings.PayPeriodStart);
            var earliest = period.Start;
            var zones = (await _context.Locations.AsNoTracking().Where(l => l.CompanyId == companyId).Select(l => l.TimeZone).ToListAsync())
                .Select(z => LineupTime.TryResolve(z, out var zone) ? zone : companyZone).Append(companyZone).ToList();
            // A site can be a day ahead of the company: the latest local date of any of them counts.
            DateOnly LatestDay(DateTime utc) => zones.Max(z => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), z)));

            // A rule already in force somewhere stays as it is for the day it started.
            var anywhere = LatestDay(now);
            var inForce = await _context.BreakRuleVersions.AsNoTracking()
                .Where(v => v.CompanyId == companyId && v.EffectiveFrom <= anywhere)
                .OrderByDescending(v => v.EffectiveFrom).Select(v => (DateOnly?)v.EffectiveFrom).FirstOrDefaultAsync();
            if (inForce is { } since && since >= earliest) earliest = since.AddDays(1);

            // A device clock can run ahead; a bad stamp years away must not block every change.
            var ahead = now.AddDays(1);
            var last = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.EventDate <= ahead && PunchTypes.StoredVariants.Contains(e.EventType))
                .OrderByDescending(e => e.EventDate).Select(e => (DateTime?)e.EventDate).FirstOrDefaultAsync();
            if (last is { } at && LatestDay(at) >= earliest) earliest = LatestDay(at).AddDays(1);

            var approved = await _context.ShiftSummaryApprovals.AsNoTracking()
                .Where(a => a.CompanyId == companyId && a.Status == ShiftSummaryApprovalService.Approved)
                .OrderByDescending(a => a.Day).Select(a => (DateTime?)a.Day).FirstOrDefaultAsync();
            if (approved is { } day && DateOnly.FromDateTime(day) >= earliest) earliest = DateOnly.FromDateTime(day).AddDays(1);

            var suggested = period.End.AddDays(1);
            return (today, earliest, suggested > earliest ? suggested : earliest);
        }
    }
}
