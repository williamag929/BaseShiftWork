using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IPtoService
    {
        Task<decimal> GetBalance(string companyId, int personId, DateTime? asOf = null);
        /// <summary>Today's balance, months not written down yet included. Writes nothing.</summary>
        Task<decimal> PeekBalance(string companyId, int personId);
        Task EnsureAccruedUpTo(string companyId, int personId, DateTime asOf);
        Task<(decimal before, decimal after)> ApplyTimeOff(string companyId, int personId, decimal hours, string reason);
        /// <summary>Gives back what a time off request took. Nothing if it took none or it was already returned.</summary>
        Task ReturnTimeOff(string companyId, int personId, int timeOffRequestId);
        Task ConfigurePersonPto(string companyId, int personId, decimal? accrualPerMonth, decimal? startingBalance, DateTime? startDate);
    }

    public class PtoService : IPtoService
    {
        private readonly ShiftWorkContext _context;
        private readonly ILogger<PtoService> _logger;

        public PtoService(ShiftWorkContext context, ILogger<PtoService> logger)
        {
            _context = context;
            _logger = logger;
        }

        private static DateTime EndOfToday => DateTime.UtcNow.Date.AddDays(1).AddTicks(-10);

        public async Task<decimal> GetBalance(string companyId, int personId, DateTime? asOf = null)
        {
            await EnsureAccruedUpTo(companyId, personId, asOf ?? DateTime.UtcNow);
            // A row written a moment after another one today is dated just after it, maybe just after "now".
            return await BalanceUntil(companyId, personId, asOf is { } day && day < DateTime.UtcNow ? day : EndOfToday);
        }

        public async Task<decimal> PeekBalance(string companyId, int personId)
        {
            var person = await _context.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person == null) return 0m;
            var missing = await MissingMonths(person, DateTime.UtcNow);
            return await BalanceUntil(companyId, personId, EndOfToday) + missing.Count * (person.PtoAccrualRatePerMonth ?? 0m);
        }

        private async Task<decimal> BalanceUntil(string companyId, int personId, DateTime until)
        {
            var balance = await _context.PTOLedgers
                .Where(l => l.CompanyId == companyId && l.PersonId == personId && l.EntryDate <= until)
                .OrderBy(l => l.EntryDate)
                .Select(l => (decimal?)l.BalanceAfter)
                .LastOrDefaultAsync();

            if (balance.HasValue) return balance.Value;

            // Seed from person config if no ledger exists
            var person = await _context.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            return person?.PtoStartingBalance ?? 0m;
        }

        /// <summary>The months whose accrual is due and not written. Never a month that hasn't come.</summary>
        private async Task<List<DateTime>> MissingMonths(Person person, DateTime asOf)
        {
            var missing = new List<DateTime>();
            if ((person.PtoAccrualRatePerMonth ?? 0m) <= 0) return missing; // no accrual configured

            if (asOf > DateTime.UtcNow) asOf = DateTime.UtcNow;
            var start = person.PtoStartDate ?? asOf; // default: accrual starts now if not set
            var lastAccrued = person.PtoLastAccruedAt ?? start.AddMonths(-1);

            var month = new DateTime(lastAccrued.Year, lastAccrued.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
            var endMonth = new DateTime(asOf.Year, asOf.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            for (; month <= endMonth; month = month.AddMonths(1))
            {
                var label = Label(month);
                if (!await _context.PTOLedgers.AnyAsync(l => l.CompanyId == person.CompanyId && l.PersonId == person.PersonId && l.Reason == label))
                    missing.Add(month);
            }
            return missing;
        }

        private static string Label(DateTime month) => $"Accrual {month.ToString("yyyy-MM", CultureInfo.InvariantCulture)}";

        public Task EnsureAccruedUpTo(string companyId, int personId, DateTime asOf) => OneAtATime(companyId, personId, async () =>
        {
            var person = await _context.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person == null || (person.PtoAccrualRatePerMonth ?? 0m) <= 0) return false;

            var rate = person.PtoAccrualRatePerMonth!.Value;
            var balance = await GetLatestBalanceInternal(companyId, personId);
            foreach (var month in await MissingMonths(person, asOf))
            {
                balance += rate;
                _context.PTOLedgers.Add(new PTOLedger
                {
                    CompanyId = companyId,
                    PersonId = personId,
                    EntryDate = await AfterTheLatest(companyId, personId, month),
                    HoursChange = rate,
                    Reason = Label(month),
                    BalanceAfter = balance
                });
                // One month at a time, so the next one is dated after this one.
                await _context.SaveChangesAsync();
            }

            var until = asOf > DateTime.UtcNow ? DateTime.UtcNow : asOf;
            var accrued = new DateTime(until.Year, until.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            if (person.PtoLastAccruedAt == null || person.PtoLastAccruedAt < accrued) person.PtoLastAccruedAt = accrued;
            await _context.SaveChangesAsync();
            return true;
        });

        /// <summary>
        /// One person's ledger is written by one caller at a time: each row carries the balance after the one before.
        /// The lock lasts as long as the transaction, the caller's when there is one.
        /// </summary>
        private async Task<T> OneAtATime<T>(string companyId, int personId, Func<Task<T>> work)
        {
            if (!_context.Database.IsNpgsql()) return await work();

            await using IDbContextTransaction? own = _context.Database.CurrentTransaction == null ? await _context.Database.BeginTransactionAsync() : null;
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"pto|{companyId}|{personId}"}, 0))");
            var result = await work();
            if (own != null) await own.CommitAsync();
            return result;
        }

        public Task<(decimal before, decimal after)> ApplyTimeOff(string companyId, int personId, decimal hours, string reason) => OneAtATime(companyId, personId, async () =>
        {
            await EnsureAccruedUpTo(companyId, personId, DateTime.UtcNow);
            var before = await GetLatestBalanceInternal(companyId, personId);
            var after = before - hours;
            _context.PTOLedgers.Add(new PTOLedger
            {
                CompanyId = companyId,
                PersonId = personId,
                EntryDate = await AfterTheLatest(companyId, personId, DateTime.UtcNow),
                HoursChange = -hours,
                Reason = reason,
                BalanceAfter = after
            });
            await _context.SaveChangesAsync();
            return (before, after);
        });

        public Task ReturnTimeOff(string companyId, int personId, int timeOffRequestId) => OneAtATime(companyId, personId, async () =>
        {
            var taken = $"TimeOff #{timeOffRequestId} (";
            var returned = $"TimeOff #{timeOffRequestId} undone";
            var rows = await _context.PTOLedgers.AsNoTracking()
                .Where(l => l.CompanyId == companyId && l.PersonId == personId && (l.Reason.StartsWith(taken) || l.Reason == returned))
                .ToListAsync();
            var hours = -rows.Sum(l => l.HoursChange);
            if (hours <= 0) return false;

            await EnsureAccruedUpTo(companyId, personId, DateTime.UtcNow);
            _context.PTOLedgers.Add(new PTOLedger
            {
                CompanyId = companyId,
                PersonId = personId,
                EntryDate = await AfterTheLatest(companyId, personId, DateTime.UtcNow),
                HoursChange = hours,
                Reason = returned,
                BalanceAfter = await GetLatestBalanceInternal(companyId, personId) + hours
            });
            await _context.SaveChangesAsync();
            return true;
        });

        /// <summary>The balance is the one on the latest row, so a new row is never dated before an earlier one of the same day.</summary>
        private async Task<DateTime> AfterTheLatest(string companyId, int personId, DateTime wanted)
        {
            var tomorrow = DateTime.UtcNow.Date.AddDays(1);
            var latest = await _context.PTOLedgers
                .Where(l => l.CompanyId == companyId && l.PersonId == personId && l.EntryDate < tomorrow)
                .MaxAsync(l => (DateTime?)l.EntryDate);
            return latest >= wanted ? latest.Value.AddMilliseconds(1) : wanted;
        }

        public async Task ConfigurePersonPto(string companyId, int personId, decimal? accrualPerMonth, decimal? startingBalance, DateTime? startDate)
        {
            var person = await _context.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person == null) return;
            person.PtoAccrualRatePerMonth = accrualPerMonth;
            person.PtoStartingBalance = startingBalance;
            person.PtoStartDate = startDate;
            await _context.SaveChangesAsync();
        }

        private async Task<decimal> GetLatestBalanceInternal(string companyId, int personId)
        {
            var last = await _context.PTOLedgers
                .Where(l => l.CompanyId == companyId && l.PersonId == personId)
                .OrderBy(l => l.EntryDate)
                .Select(l => (decimal?)l.BalanceAfter)
                .LastOrDefaultAsync();
            if (last.HasValue) return last.Value;
            var person = await _context.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            return person?.PtoStartingBalance ?? 0m;
        }
    }
}
