using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public record BackfillReview(string CompanyId, string Email, string Reason, IReadOnlyList<int> PersonIds, IReadOnlyList<string> CompanyUserIds);

    public class BackfillReport
    {
        public int KeepPassword { get; set; }
        public int CreatePassword { get; set; }
        public int Completed { get; set; }
        public int WithoutAccess { get; set; }
        public List<BackfillReview> Review { get; } = new();
    }

    /// <summary>
    /// Gives an account to people who already sign in. Run by an administrator, never at startup, and as many
    /// times as needed: it only adds what is missing.
    /// </summary>
    public class AccountBackfill
    {
        private record Row(string CompanyId, List<Person> People, List<CompanyUser> Users);

        private readonly ShiftWorkContext _db;
        private readonly IAccountService _accounts;

        public AccountBackfill(ShiftWorkContext db, IAccountService accounts)
        {
            _db = db;
            _accounts = accounts;
        }

        public async Task<BackfillReport> RunAsync(bool write)
        {
            var report = new BackfillReport();
            var people = await _db.Persons.Where(p => p.Status != "Inactive" && !p.IsSandbox && p.Email != null && p.Email != "").ToListAsync();
            var users = (await _db.CompanyUsers.Where(u => u.IsActive && u.Email != null && u.Email != "").ToListAsync())
                .Where(u => !u.Uid.StartsWith(InviteToken.Prefix) && !u.Uid.StartsWith("temp_")).ToList();
            var joined = (await _db.CompanyUserProfiles.Where(p => p.IsActive && p.PersonId != null).Select(p => new { p.CompanyUserId, p.PersonId }).ToListAsync())
                .Select(p => (p.CompanyUserId, p.PersonId!.Value)).ToHashSet();

            var emails = people.Select(p => p.Email).Concat(users.Select(u => u.Email)).Select(Key).Distinct().Order();
            foreach (var email in emails)
            {
                var companies = people.Where(p => Key(p.Email) == email).Select(p => p.CompanyId)
                    .Concat(users.Where(u => Key(u.Email) == email).Select(u => u.CompanyId)).Distinct()
                    .Select(id => new Row(id, people.Where(p => p.CompanyId == id && Key(p.Email) == email).ToList(), users.Where(u => u.CompanyId == id && Key(u.Email) == email).ToList()))
                    .ToList();
                await OneAsync(email, companies, joined, report, write);
            }
            return report;
        }

        private static string Key(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

        private async Task OneAsync(string email, List<Row> companies, HashSet<(string, int)> joined, BackfillReport report, bool write)
        {
            var toPeople = new List<Person>();
            var toUsers = new List<CompanyUser>();
            string? hash = null;
            var trusted = companies.Count == 1;

            foreach (var row in companies)
            {
                void Review(string reason) => report.Review.Add(new BackfillReview(row.CompanyId, email, reason, row.People.Select(p => p.PersonId).ToList(), row.Users.Select(u => u.CompanyUserId).ToList()));
                if (row.People.Count > 1 || row.Users.Count > 1)
                {
                    Review("two records with this email");
                    trusted = false;
                    continue;
                }
                var person = row.People.SingleOrDefault();
                var user = row.Users.SingleOrDefault();
                if (user == null && string.IsNullOrEmpty(person!.PasswordHash))
                {
                    // An employee who only uses the kiosk. They get an account when somebody invites them.
                    if (person.AccountId == null) report.WithoutAccess++;
                    continue;
                }

                if (user != null) toUsers.Add(user);
                if (person != null && (user == null || joined.Contains((user.CompanyUserId, person.PersonId))))
                {
                    toPeople.Add(person);
                    hash = person.PasswordHash;
                }
                else
                {
                    trusted = false;
                    if (person != null && person.AccountId == null) Review("employee and user with nothing joining them");
                }
            }

            if (toPeople.All(p => p.AccountId != null) && toUsers.All(u => u.AccountId != null)) return;
            var account = await _accounts.FindByEmailAsync(email);
            if (account != null)
            {
                // A company the account already belongs to can be completed. Another one needs an invitation: the
                // password may come from a company that wrote this email on an employee of its own.
                var known = toPeople.Where(p => p.AccountId == account.Id).Select(p => p.CompanyId).Concat(toUsers.Where(u => u.AccountId == account.Id).Select(u => u.CompanyId)).ToHashSet();
                foreach (var row in companies.Where(r => !known.Contains(r.CompanyId) && (r.People.Any(toPeople.Contains) || r.Users.Any(toUsers.Contains))))
                    report.Review.Add(new BackfillReview(row.CompanyId, email, "already has an account: send an invitation", row.People.Select(p => p.PersonId).ToList(), row.Users.Select(u => u.CompanyUserId).ToList()));
                toPeople.RemoveAll(p => p.AccountId != null || !known.Contains(p.CompanyId));
                toUsers.RemoveAll(u => u.AccountId != null || !known.Contains(u.CompanyId));
                if (toPeople.Count + toUsers.Count == 0) return;
                report.Completed++;
            }
            else
            {
                var keep = trusted && !string.IsNullOrEmpty(hash);
                if (keep) report.KeepPassword++; else report.CreatePassword++;
                var name = toUsers.FirstOrDefault()?.DisplayName ?? toPeople.FirstOrDefault()?.Name;
                account = _accounts.New(email, string.IsNullOrWhiteSpace(name) ? email : name, toPeople.FirstOrDefault()?.PreferredLanguage);
                account.PasswordHash = keep ? hash : null;
                account.MustResetPassword = !keep;
                if (write) _db.Users.Add(account);
            }
            if (!write) return;
            foreach (var person in toPeople) person.AccountId = account.Id;
            foreach (var user in toUsers) user.AccountId = account.Id;
            await _db.SaveChangesAsync();
        }

        // ── Command line ─────────────────────────────────────────────────────

        /// <summary>dotnet ShiftWork.Api.dll accounts preview | create</summary>
        public static async Task<int> RunCommandAsync(IServiceProvider services, string? verb, TextWriter output)
        {
            if (verb is not ("preview" or "create"))
            {
                await output.WriteLineAsync("Use: accounts preview   (writes nothing)\n     accounts create    (creates the missing accounts)");
                return 2;
            }
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
            if ((await db.Database.GetPendingMigrationsAsync()).Any())
            {
                await output.WriteLineAsync("The database is not up to date. Start the API once and run this again.");
                return 1;
            }
            await PrintAsync(await scope.ServiceProvider.GetRequiredService<AccountBackfill>().RunAsync(write: verb == "create"), verb == "create", output);
            return 0;
        }

        public static async Task PrintAsync(BackfillReport report, bool written, TextWriter output)
        {
            await output.WriteLineAsync(written ? "Accounts created" : "Preview. Nothing was written");
            await output.WriteLineAsync($"  Keep their password:           {report.KeepPassword}");
            await output.WriteLineAsync($"  Must create one from an email: {report.CreatePassword}");
            await output.WriteLineAsync($"  Completed (person or user):    {report.Completed}");
            await output.WriteLineAsync($"  Without access, no account:    {report.WithoutAccess}");
            await output.WriteLineAsync($"To review by hand: {report.Review.Count}");
            foreach (var item in report.Review)
                await output.WriteLineAsync($"  company {item.CompanyId}  {Short(item.Email)}  {item.Reason}  people [{string.Join(", ", item.PersonIds)}]  users [{string.Join(", ", item.CompanyUserIds)}]");
        }

        private static string Short(string email)
        {
            var at = email.IndexOf('@');
            return at < 1 ? "***" : $"{email[0]}***{email[at..]}";
        }
    }
}
