using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public interface IAccountDeletionService
    {
        /// <summary>What deleting would do and what stands in the way. Changes nothing.</summary>
        Task<AccountResult> PreviewAsync(Guid accountId);

        /// <summary>
        /// Erases what is the person's in every company of the account. The name, the employee number and the
        /// worked hours stay: they are the company's payroll record.
        /// </summary>
        Task<AccountResult> DeleteAsync(Guid accountId, string password, string? code);
    }

    public class AccountDeletionService : IAccountDeletionService
    {
        private const string Inactive = "Inactive";
        private const string Erased = "[erased]";

        // What is the person's in each kind of record, as the audit history keeps it.
        private static readonly Dictionary<string, string[]> Personal = new()
        {
            [nameof(Person)] = new[] { "Email", "PhoneNumber", "Address", "City", "State", "Region", "Street", "Building", "Floor", "Pin", "PhotoUrl", "PreferredLanguage", "PasswordHash", "AccountId" },
            [nameof(ShiftEvent)] = new[] { "GeoLocation", "KioskDevice", "PhotoUrl", "GeofenceDistanceMeters" },
            [nameof(KioskRefusedPunch)] = new[] { "GeoLocation", "KioskDevice", "PhotoUrl", "AnswersJson" },
            [nameof(TimeOffRequest)] = new[] { "Reason", "ApprovalNotes" },
            [nameof(Credential)] = new[] { "Name", "Type", "IssuingAuthority", "CredentialNumber", "IssueDate", "ExpiryDate", "DocumentUrl" },
            [nameof(CompanyUser)] = new[] { "Email", "PhotoURL", "AccountId", "Uid" },
            [nameof(DeviceToken)] = new[] { "DeviceName", "Token" },
            [nameof(Invitation)] = new[] { "Email" },
            [nameof(SafetyAcknowledgment)] = new[] { "Notes" },
            [nameof(ReplacementRequest)] = new[] { "Notes" },
            [nameof(ScheduleShift)] = new[] { "GeoLocation" },
        };

        private sealed record Plan(List<Person> People, List<CompanyUser> Users, List<Company> Companies, List<Company> Closing, List<DeletionBlocker> Blockers);

        private readonly ShiftWorkContext _db;
        private readonly TimeProvider _clock;
        private readonly ISecondStepService _secondStep;
        private readonly IAccountSessionService _sessions;
        private readonly IAccountEmails _emails;
        private readonly IBillingService _billing;
        private readonly MaintenanceSignal _maintenance;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AccountDeletionService> _logger;

        public AccountDeletionService(ShiftWorkContext db, TimeProvider clock, ISecondStepService secondStep, IAccountSessionService sessions,
            IAccountEmails emails, IBillingService billing, MaintenanceSignal maintenance, IConfiguration configuration,
            ILogger<AccountDeletionService> logger)
        {
            _db = db;
            _clock = clock;
            _secondStep = secondStep;
            _sessions = sessions;
            _emails = emails;
            _billing = billing;
            _maintenance = maintenance;
            _configuration = configuration;
            _logger = logger;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;

        public async Task<AccountResult> PreviewAsync(Guid accountId)
        {
            var account = await _db.Users.FindAsync(accountId);
            if (account == null) return AccountResult.WrongSignIn;
            var plan = await PlanAsync(accountId);
            return AccountResult.Ok(new DeletionPreview(account.TwoFactorEnabled,
                plan.Companies.Select(c => c.Name).ToList(), plan.Closing.Select(c => c.Name).ToList(), plan.Blockers));
        }

        public async Task<AccountResult> DeleteAsync(Guid accountId, string password, string? code)
        {
            var account = await _db.Users.FindAsync(accountId);
            if (account == null) return AccountResult.Done; // already gone
            if (await _secondStep.VerifyOwnerAsync(account, password, code) is { } refused) return refused;

            var plan = await PlanAsync(accountId);
            if (plan.Blockers.Count > 0) return AccountResult.Problem(409, plan.Blockers[0].Code);

            // Before anything is erased: a company nobody can sign in to must not go on being charged.
            var cancelled = plan.Closing.Select(c => c.CompanyId).ToHashSet();
            foreach (var companyId in cancelled)
                if (!await _billing.CancelForClosureAsync(companyId))
                    return AccountResult.Problem(502, "subscription_not_cancelled");

            var (email, name, language) = (account.Email!, account.DisplayName, account.PreferredLanguage);
            _db.ChangeTracker.Clear();
            await using (var transaction = await _db.Database.BeginTransactionAsync())
            {
                // Two administrators deleting at once would otherwise each see the other one still there.
                if (_db.Database.IsNpgsql())
                    foreach (var key in plan.Companies.Select(c => c.CompanyId).OrderBy(id => id, StringComparer.Ordinal).Prepend(accountId.ToString()))
                        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"account-deletion|{key}"}, 0))");

                // A punch being saved now would slip past: wait for it, and keep the next one waiting.
                if (_db.Database.IsNpgsql())
                {
                    var people = plan.People.OrderBy(p => p.CompanyId, StringComparer.Ordinal).ThenBy(p => p.PersonId).ToList();
                    foreach (var key in people.Select(p => $"punch|{p.CompanyId}|{p.PersonId}").Concat(people.Select(p => $"kiosk-pin|{p.CompanyId}|{p.PersonId}")))
                        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
                }

                if (!await _db.Users.AnyAsync(a => a.Id == accountId)) return AccountResult.Done;
                plan = await PlanAsync(accountId);
                if (plan.Blockers.Count > 0) return AccountResult.Problem(409, plan.Blockers[0].Code);
                if (plan.Closing.Any(c => !cancelled.Contains(c.CompanyId))) return AccountResult.Problem(409, "try_again");

                await EraseAsync(accountId, email, account.EmailConfirmed, name, plan);
                _db.PendingDepartureNotices.AddRange(plan.People
                    .Where(p => p.Status != Inactive && !p.IsSandbox && plan.Closing.All(c => c.CompanyId != p.CompanyId))
                    .Select(p => new { p.CompanyId, p.Name }).Distinct()
                    .Select(p => new PendingDepartureNotice { CompanyId = p.CompanyId, Name = p.Name, CreatedAt = Now }));
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            _db.ChangeTracker.Clear();
            SiteScopeCache.Changed();

            _emails.Queue(AccountEmailKind.AccountDeleted, email, name, language);
            // In the background: the phone must not wait for it, and it is written down already.
            _maintenance.Wake();
            return AccountResult.Done;
        }

        // ── What stands in the way ───────────────────────────────────────────

        private async Task<Plan> PlanAsync(Guid accountId)
        {
            var people = await _db.Persons.AsNoTracking().Where(p => p.AccountId == accountId).ToListAsync();
            var users = await _db.CompanyUsers.AsNoTracking().Where(u => u.AccountId == accountId).ToListAsync();
            var ids = people.Select(p => p.CompanyId).Concat(users.Select(u => u.CompanyId)).Distinct().ToList();
            // A second record of theirs that was never linked, told by the address they proved is theirs.
            var account = await _db.Users.AsNoTracking().Where(a => a.Id == accountId).Select(a => new { a.Email, a.EmailConfirmed }).FirstOrDefaultAsync();
            if (account is { EmailConfirmed: true, Email: { Length: > 0 } address })
                people.AddRange(await _db.Persons.AsNoTracking().Where(p => p.AccountId == null && p.Email == address && ids.Contains(p.CompanyId)).ToListAsync());
            var companies = (await _db.Companies.AsNoTracking().Where(c => ids.Contains(c.CompanyId)).ToListAsync())
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var closing = new List<Company>();
            var blockers = new List<DeletionBlocker>();

            foreach (var company in companies)
            {
                foreach (var person in people.Where(p => p.CompanyId == company.CompanyId && p.Status != Inactive && !p.IsSandbox))
                {
                    if (await IsClockedInAsync(person)) blockers.Add(new DeletionBlocker("clocked_in", company.Name));
                }

                if (company.ClosedAt != null || !await IsTheOnlyAdminAsync(company.CompanyId, accountId)) continue;
                if (await HasOtherPeopleAsync(company.CompanyId, accountId, people.Select(p => p.PersonId).ToList())) blockers.Add(new DeletionBlocker("only_admin", company.Name));
                else closing.Add(company);
            }
            return new Plan(people, users, companies, closing, blockers);
        }

        private async Task<bool> IsClockedInAsync(Person person)
        {
            var last = await _db.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == person.CompanyId && e.PersonId == person.PersonId && PunchTypes.StoredVariants.Contains(e.EventType))
                .OrderByDescending(e => e.EventDate).Select(e => e.EventType).FirstOrDefaultAsync();
            return last != null && PunchTypes.Normalize(last) != PunchTypes.ClockOut;
        }

        private async Task<bool> IsTheOnlyAdminAsync(string companyId, Guid accountId)
        {
            try
            {
                await LastAdmin.KeepOneAsync(_db, companyId, user => user.AccountId == accountId);
                return false;
            }
            catch (LastAdminException)
            {
                return true;
            }
        }

        private async Task<bool> HasOtherPeopleAsync(string companyId, Guid accountId, List<int> theirs)
        {
            if (await _db.Persons.AnyAsync(p => p.CompanyId == companyId && p.Status != Inactive && !p.IsSandbox && !theirs.Contains(p.PersonId) && (p.AccountId == null || p.AccountId != accountId)))
                return true;
            // Somebody only invited has never signed in, so there is nobody to leave without a company.
            var others = await _db.CompanyUsers.AsNoTracking()
                .Where(u => u.CompanyId == companyId && u.IsActive && (u.AccountId == null || u.AccountId != accountId))
                .Select(u => u.Uid).ToListAsync();
            return others.Any(uid => !uid.StartsWith(InviteToken.Prefix, StringComparison.Ordinal) && !uid.StartsWith("temp_", StringComparison.Ordinal));
        }

        // ── Erase ────────────────────────────────────────────────────────────

        private async Task EraseAsync(Guid accountId, string email, bool confirmed, string name, Plan plan)
        {
            var now = Now;
            var photoBucket = PhotoFile.Bucket(_configuration);
            var documentBucket = _configuration["AWS_S3_BUCKET_NAME"] ?? "shiftwork-documents";
            var photos = new HashSet<string>(StringComparer.Ordinal);
            var documents = new HashSet<string>(StringComparer.Ordinal);
            void Photo(string? url)
            {
                if (PhotoLinks.KeyOf(url, photoBucket) is { } key) photos.Add(key);
            }

            // A photo or document replaced long ago is only known by the history, which is about to forget it.
            void Found(string companyId, string field, string value)
            {
                if (field != "DocumentUrl") Photo(value);
                else if (value.StartsWith($"credentials/{companyId}/", StringComparison.Ordinal)) documents.Add(value);
            }

            await _sessions.EndAllAsync(accountId, "account_deleted");

            // Only the companies of the account. An address nobody proved is theirs says nothing about other records.
            var companyIds = plan.Companies.Select(c => c.CompanyId).ToList();
            var invited = await _db.Invitations.AsNoTracking().Where(i => confirmed && i.Email == email && companyIds.Contains(i.CompanyId))
                .Select(i => new { i.CompanyId, i.InvitationId }).ToListAsync();

            foreach (var companyId in companyIds)
            {
                var closing = plan.Closing.Any(c => c.CompanyId == companyId);
                var people = plan.People.Where(p => p.CompanyId == companyId).ToList();
                var personIds = people.Select(p => p.PersonId).ToList();
                var userIds = plan.Users.Where(u => u.CompanyId == companyId).Select(u => u.CompanyUserId).ToList();
                var shown = people.Select(p => p.Name).FirstOrDefault()
                    ?? plan.Users.Where(u => u.CompanyId == companyId && !u.DisplayName.Contains('@')).Select(u => u.DisplayName).FirstOrDefault()
                    ?? (name.Contains('@') ? "" : name);

                var punches = _db.ShiftEvents.Where(e => e.CompanyId == companyId && personIds.Contains(e.PersonId));
                var refused = _db.KioskRefusedPunches.Where(r => r.CompanyId == companyId && personIds.Contains(r.PersonId));
                var timeOff = _db.TimeOffRequests.Where(t => t.CompanyId == companyId && personIds.Contains(t.PersonId));
                var credentials = _db.Credentials.Where(c => c.CompanyId == companyId && personIds.Contains(c.PersonId));
                var shifts = _db.ScheduleShifts.Where(s => s.CompanyId == companyId && personIds.Contains(s.PersonId));
                var shiftIds = await shifts.Select(s => s.ScheduleShiftId).ToListAsync();
                var replacements = _db.ReplacementRequests.Where(r => r.CompanyId == companyId && (shiftIds.Contains(r.ShiftId)
                    || (r.InitiatedBy != null && personIds.Contains(r.InitiatedBy.Value)) || (r.AcceptedBy != null && personIds.Contains(r.AcceptedBy.Value))));
                var signatures = _db.SafetyAcknowledgments.Where(a => personIds.Contains(a.PersonId)
                    && _db.SafetyContents.Any(c => c.SafetyContentId == a.SafetyContentId && c.CompanyId == companyId));

                // The files, before the links to them are forgotten.
                foreach (var person in people) Photo(person.PhotoUrl);
                foreach (var user in plan.Users.Where(u => u.CompanyId == companyId)) Photo(user.PhotoURL);
                foreach (var url in await punches.Where(e => e.PhotoUrl != null).Select(e => e.PhotoUrl).ToListAsync()) Photo(url);
                foreach (var url in await refused.Where(r => r.PhotoUrl != null).Select(r => r.PhotoUrl).ToListAsync()) Photo(url);
                var folder = $"credentials/{companyId}/";
                foreach (var key in await credentials.Where(c => c.DocumentUrl != null).Select(c => c.DocumentUrl!).ToListAsync())
                    if (key.StartsWith(folder, StringComparison.Ordinal)) documents.Add(key);

                await RedactAuditAsync(companyId, confirmed ? email : null, shown, people, Found, new Dictionary<string, List<string>>
                {
                    [nameof(Person)] = Ids(personIds),
                    [nameof(ShiftEvent)] = Ids(await punches.Select(e => e.EventLogId).ToListAsync()),
                    [nameof(KioskRefusedPunch)] = Ids(await refused.Select(r => r.KioskRefusedPunchId).ToListAsync()),
                    [nameof(TimeOffRequest)] = Ids(await timeOff.Select(t => t.TimeOffRequestId).ToListAsync()),
                    [nameof(Credential)] = Ids(await credentials.Select(c => c.CredentialId).ToListAsync()),
                    [nameof(CompanyUser)] = userIds,
                    [nameof(DeviceToken)] = new(),
                    [nameof(Invitation)] = Ids(invited.Where(i => i.CompanyId == companyId).Select(i => i.InvitationId)),
                    [nameof(SafetyAcknowledgment)] = Ids(await signatures.Select(a => a.AcknowledgmentId).ToListAsync()),
                    [nameof(ReplacementRequest)] = Ids(await replacements.Select(r => r.RequestId).ToListAsync()),
                    [nameof(ScheduleShift)] = Ids(shiftIds),
                });
                await ForgetTypedAnswersAsync(companyId, await punches.Select(e => e.EventLogId).ToListAsync(), await refused.Where(r => r.AnswersJson != null).AsNoTracking().ToListAsync());

                await punches.ExecuteUpdateAsync(s => s.SetProperty(e => e.GeoLocation, (string?)null).SetProperty(e => e.KioskDevice, (string?)null)
                    .SetProperty(e => e.PhotoUrl, (string?)null).SetProperty(e => e.GeofenceDistanceMeters, (double?)null));
                await refused.ExecuteUpdateAsync(s => s.SetProperty(r => r.GeoLocation, (string?)null).SetProperty(r => r.KioskDevice, (string?)null)
                    .SetProperty(r => r.PhotoUrl, (string?)null));
                await shifts.ExecuteUpdateAsync(s => s.SetProperty(x => x.GeoLocation, (string?)null));
                // The reason of an absence can say something about somebody's health. The paid hours stay.
                await timeOff.ExecuteUpdateAsync(s => s.SetProperty(t => t.Reason, (string?)null).SetProperty(t => t.ApprovalNotes, (string?)null));
                await timeOff.Where(t => t.Status == "Pending").ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, "Cancelled"));
                await replacements.ExecuteUpdateAsync(s => s.SetProperty(r => r.Notes, (string?)null));
                await signatures.ExecuteUpdateAsync(s => s.SetProperty(a => a.Notes, (string?)null));
                await credentials.ExecuteDeleteAsync();
                await _db.DeviceTokens.Where(t => t.CompanyId == companyId && personIds.Contains(t.PersonId)).ExecuteDeleteAsync();
                await _db.ShiftOffers.Where(o => o.CompanyId == companyId && personIds.Contains(o.PersonId) && (o.Answer == null || o.Answer == ShiftOffer.Asked))
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Answer, ShiftOffer.Declined).SetProperty(o => o.AnsweredAt, (DateTime?)now));
                await _db.Invitations.Where(i => i.CompanyId == companyId && personIds.Contains(i.PersonId)).ExecuteDeleteAsync();

                await _db.UserRoles.Where(r => r.CompanyId == companyId && userIds.Contains(r.CompanyUserId)).ExecuteDeleteAsync();
                await _db.UserLocationScopes.Where(r => r.CompanyId == companyId && userIds.Contains(r.CompanyUserId)).ExecuteDeleteAsync();
                await _db.CompanyUserProfiles.Where(p => p.CompanyId == companyId
                    && (userIds.Contains(p.CompanyUserId) || (p.PersonId != null && personIds.Contains(p.PersonId.Value)))).ExecuteDeleteAsync();
                foreach (var user in plan.Users.Where(u => u.CompanyId == companyId))
                {
                    var uid = $"deleted_{Guid.NewGuid():N}";
                    var display = user.DisplayName.Contains('@') ? shown : user.DisplayName;
                    await _db.CompanyUsers.Where(u => u.CompanyId == companyId && u.CompanyUserId == user.CompanyUserId)
                        .ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "").SetProperty(u => u.Uid, uid).SetProperty(u => u.DisplayName, display)
                            .SetProperty(u => u.PhotoURL, (string?)null).SetProperty(u => u.AccountId, (Guid?)null).SetProperty(u => u.IsActive, false)
                            .SetProperty(u => u.EmailVerified, false).SetProperty(u => u.Theme, (string?)null).SetProperty(u => u.UpdatedAt, now));
                }

                await _db.Persons.Where(p => p.CompanyId == companyId && personIds.Contains(p.PersonId))
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.Email, "").SetProperty(p => p.PhoneNumber, (string?)null)
                        .SetProperty(p => p.Address, (string?)null).SetProperty(p => p.City, (string?)null).SetProperty(p => p.State, (string?)null)
                        .SetProperty(p => p.Region, (string?)null).SetProperty(p => p.Street, (string?)null).SetProperty(p => p.Building, (string?)null)
                        .SetProperty(p => p.Floor, (string?)null).SetProperty(p => p.Pin, (string?)null).SetProperty(p => p.PhotoUrl, (string?)null)
                        .SetProperty(p => p.PasswordHash, (string?)null).SetProperty(p => p.AccountId, (Guid?)null)
                        .SetProperty(p => p.PreferredLanguage, (string?)null).SetProperty(p => p.StatusShiftWork, (string?)null).SetProperty(p => p.ErasedAt, (DateTime?)now)
                        .SetProperty(p => p.Status, Inactive).SetProperty(p => p.LastUpdatedAt, (DateTime?)now).SetProperty(p => p.LastUpdatedBy, "System"));

                if (confirmed) await ReplaceEmailAsync(companyId, email, shown);
                if (closing) await CloseAsync(companyId, email, now);

                foreach (var personId in personIds)
                    _db.AuditHistories.Add(new AuditHistory
                    {
                        Id = Guid.NewGuid(), CompanyId = companyId, EntityName = nameof(Person), EntityId = personId.ToString(), ActionType = "Updated",
                        ActionDate = now, UserId = "account-owner", UserName = shown, ChangeDescription = "Account deleted by its owner",
                    });
            }

            await _db.SignInEvents.Where(e => e.AccountId == accountId || (confirmed && e.Email == email))
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Email, "").SetProperty(e => e.Device, (string?)null)
                    .SetProperty(e => e.Address, (string?)null).SetProperty(e => e.AccountId, (Guid?)null));
            await _db.Invitations.Where(i => confirmed && i.Email == email).ExecuteDeleteAsync();

            await _db.AccountSessionTokens.Where(t => t.Session.AccountId == accountId).ExecuteDeleteAsync();
            await _db.AccountSessions.Where(s => s.AccountId == accountId).ExecuteDeleteAsync();
            await _db.AccountTokens.Where(t => t.AccountId == accountId).ExecuteDeleteAsync();
            await _db.UserTokens.Where(t => t.UserId == accountId).ExecuteDeleteAsync();
            await _db.UserClaims.Where(c => c.UserId == accountId).ExecuteDeleteAsync();
            await _db.UserLogins.Where(l => l.UserId == accountId).ExecuteDeleteAsync();
            await _db.Users.Where(a => a.Id == accountId).ExecuteDeleteAsync();

            await KeepSharedAsync(photoBucket, photos);
            foreach (var (bucket, key) in photos.Select(k => (photoBucket, k)).Concat(documents.Select(k => (documentBucket, k))))
                _db.PendingFileDeletions.Add(new PendingFileDeletion { Bucket = bucket, Key = key, CreatedAt = now, NextAttemptAt = now });
            await _db.SaveChangesAsync();
        }

        /// <summary>A photo another record still shows, in any company, is not the person's alone, and stays.</summary>
        private async Task KeepSharedAsync(string bucket, HashSet<string> photos)
        {
            if (photos.Count == 0) return;
            var still = new[]
            {
                _db.ShiftEvents.Where(e => e.PhotoUrl != null).Select(e => e.PhotoUrl),
                _db.Persons.Where(p => p.PhotoUrl != null).Select(p => p.PhotoUrl),
                _db.KioskRefusedPunches.Where(r => r.PhotoUrl != null).Select(r => r.PhotoUrl),
                _db.CompanyUsers.Where(u => u.PhotoURL != null).Select(u => u.PhotoURL),
                _db.Companies.Where(c => c.LogoUrl != null).Select(c => c.LogoUrl),
            };
            foreach (var links in still)
                await foreach (var url in links.AsAsyncEnumerable())
                    if (PhotoLinks.KeyOf(url, bucket) is { } key) photos.Remove(key);
        }

        /// <summary>Several records keep who did something as an email. It becomes the name.</summary>
        private async Task ReplaceEmailAsync(string companyId, string email, string name)
        {
            await _db.ShiftEvents.Where(e => e.CompanyId == companyId && e.CreatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(e => e.CreatedBy, name));
            await _db.Persons.Where(p => p.CompanyId == companyId && p.LastUpdatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(p => p.LastUpdatedBy, name));
            await _db.Schedules.Where(x => x.CompanyId == companyId && x.CreatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedBy, name));
            await _db.Schedules.Where(x => x.CompanyId == companyId && x.UpdatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedBy, name));
            await _db.Schedules.Where(x => x.CompanyId == companyId && x.VoidedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.VoidedBy, name));
            await _db.ScheduleShifts.Where(x => x.CompanyId == companyId && x.CreatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedBy, name));
            await _db.ScheduleShifts.Where(x => x.CompanyId == companyId && x.UpdatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedBy, name));
            await _db.ScheduleShifts.Where(x => x.CompanyId == companyId && x.LastUpdatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastUpdatedBy, name));
            await _db.TaskShifts.Where(x => x.CompanyId == companyId && x.CreatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedBy, name));
            await _db.TaskShifts.Where(x => x.CompanyId == companyId && x.UpdatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedBy, name));
            await _db.TaskShifts.Where(x => x.CompanyId == companyId && x.LastUpdatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastUpdatedBy, name));
            await _db.CompanyUserProfiles.Where(x => x.CompanyId == companyId && x.AssignedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.AssignedBy, name));
            await _db.CompanyUserProfiles.Where(x => x.CompanyId == companyId && x.LastUpdatedBy == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastUpdatedBy, name));
            // A note on somebody's time off can name who decided or undid it.
            var written = Contains(email);
            var noted = await _db.TimeOffRequests.AsNoTracking()
                .Where(t => t.CompanyId == companyId && t.ApprovalNotes != null && EF.Functions.ILike(EF.Functions.Collate(t.ApprovalNotes, "C"), written, "\\"))
                .Select(t => new { t.TimeOffRequestId, t.ApprovalNotes }).ToListAsync();
            var whole = Whole(email);
            foreach (var request in noted)
            {
                var note = whole.Replace(request.ApprovalNotes!, _ => name);
                await _db.TimeOffRequests.Where(t => t.CompanyId == companyId && t.TimeOffRequestId == request.TimeOffRequestId)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.ApprovalNotes, note));
            }
            var shortName = name.Length > 200 ? name[..200] : name;
            await _db.KioskRefusedPunches.Where(x => x.CompanyId == companyId && x.AcceptedByName == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.AcceptedByName, shortName));
            await _db.PunchCorrections.Where(x => x.CompanyId == companyId && x.CorrectedByName == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.CorrectedByName, shortName));
        }

        private async Task ForgetTypedAnswersAsync(string companyId, List<Guid> punches, List<KioskRefusedPunch> held)
        {
            var answers = await _db.KioskAnswers.AsNoTracking().Where(a => punches.Contains(a.ShiftEventId)).ToListAsync();
            var kept = held.ToDictionary(h => h.KioskRefusedPunchId, h => JsonSerializer.Deserialize<List<GivenAnswer>>(h.AnswersJson!)!);
            var questions = await KioskAnswers.QuestionsAsync(_db, answers.Select(a => a.KioskQuestionId).Concat(kept.Values.SelectMany(v => v).Select(a => a.KioskQuestionId)));
            string Left(int question, string text) => KioskAnswers.WithoutTypedText(text, questions.GetValueOrDefault(question));

            // Written directly: a tracked change would copy the old words into the history.
            foreach (var answer in answers)
            {
                var text = Left(answer.KioskQuestionId, answer.AnswerText);
                if (text != answer.AnswerText)
                    await _db.KioskAnswers.Where(a => a.KioskAnswerId == answer.KioskAnswerId).ExecuteUpdateAsync(s => s.SetProperty(a => a.AnswerText, text));
            }
            foreach (var (id, given) in kept)
            {
                var json = JsonSerializer.Serialize(given.Select(a => a with { AnswerText = Left(a.KioskQuestionId, a.AnswerText) }));
                await _db.KioskRefusedPunches.Where(r => r.CompanyId == companyId && r.KioskRefusedPunchId == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.AnswersJson, json));
            }
        }

        private async Task CloseAsync(string companyId, string email, DateTime now)
        {
            await _db.Companies.Where(c => c.CompanyId == companyId).ExecuteUpdateAsync(s => s.SetProperty(c => c.ClosedAt, (DateTime?)now)
                .SetProperty(c => c.SubscriptionStatus, c => c.StripeSubscriptionId == null ? c.SubscriptionStatus : "canceled")
                .SetProperty(c => c.Email, c => c.Email == email ? "" : c.Email));
            await _db.KioskDevices.Where(d => d.CompanyId == companyId && d.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.RevokedAt, (DateTime?)now).SetProperty(d => d.CodeHash, (string?)null));
            await _db.Invitations.Where(i => i.CompanyId == companyId).ExecuteDeleteAsync();
            await _db.CompanyUsers.Where(u => u.CompanyId == companyId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
            await _db.Persons.Where(p => p.CompanyId == companyId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, Inactive));
        }

        // ── Audit history ────────────────────────────────────────────────────

        // Which field of a new record's history says whose it was.
        private static readonly (string Entity, string Field)[] Owners =
        {
            (nameof(ShiftEvent), "PersonId"), (nameof(KioskRefusedPunch), "PersonId"), (nameof(TimeOffRequest), "PersonId"), (nameof(Credential), "PersonId"),
            (nameof(DeviceToken), "PersonId"), (nameof(Invitation), "PersonId"), (nameof(ScheduleShift), "PersonId"), (nameof(SafetyAcknowledgment), "PersonId"),
            (nameof(ReplacementRequest), "InitiatedBy"), (nameof(ReplacementRequest), "AcceptedBy"),
        };

        private static List<string> Ids<T>(IEnumerable<T> ids) => ids.Select(i => i!.ToString()!).ToList();

        private static string Contains(string text) => "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

        private static Regex Whole(string email)
        {
            var inJson = JsonSerializer.Serialize(email)[1..^1];
            return new($@"(?<![\p{{L}}\p{{N}}._+\-])({Regex.Escape(email)}|{Regex.Escape(inJson)})(?![\p{{L}}\p{{N}}_\-])", RegexOptions.IgnoreCase);
        }

        private static string? ValueOf(string? metadata, string field)
        {
            if (metadata == null) return null;
            try
            {
                using var json = JsonDocument.Parse(metadata);
                return json.RootElement.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static readonly string[] FileFields = { "PhotoUrl", "PhotoURL", "DocumentUrl" };

        /// <summary>
        /// The history keeps old values, so the person's are taken out of it too. email is null when the account
        /// never proved it is theirs: then nothing is searched by it.
        /// </summary>
        private async Task RedactAuditAsync(string companyId, string? email, string name, List<Person> people,
            Action<string, string, string> file, Dictionary<string, List<string>> records)
        {
            if (email != null)
            {
                await _db.AuditHistories.Where(a => a.CompanyId == companyId && a.UserName == email).ExecuteUpdateAsync(s => s.SetProperty(a => a.UserName, name));
                await _db.AuditHistories.Where(a => a.CompanyId == companyId && a.UserId == email).ExecuteUpdateAsync(s => s.SetProperty(a => a.UserId, name));
            }

            var rows = new Dictionary<Guid, AuditHistory>();
            // The person's own records lose whole fields. A row found by the email alone only loses the email.
            var own = new HashSet<Guid>();
            void Keep(AuditHistory row, bool theirs)
            {
                rows.TryAdd(row.Id, row);
                if (theirs) own.Add(row.Id);
            }
            async Task Take(IQueryable<AuditHistory> found)
            {
                foreach (var row in await found.ToListAsync()) Keep(row, theirs: true);
            }

            var history = _db.AuditHistories.Where(a => a.CompanyId == companyId);
            foreach (var (entity, ids) in records)
                if (ids.Count > 0) await Take(history.Where(a => a.EntityName == entity && ids.Contains(a.EntityId)));

            // The history of a creation can carry a temporary id, and deleted records are only known by their history.
            foreach (var person in people)
                foreach (var (entity, field) in Owners)
                {
                    var pattern = $"%\"{field}\":\"{person.PersonId}\"%";
                    await Take(history.Where(a => a.EntityName == entity && a.Metadata != null && EF.Functions.Like(EF.Functions.Collate(a.Metadata, "C"), pattern)));
                }

            var personRecords = records[nameof(Person)];
            var personIds = people.Select(p => p.PersonId).ToList();
            var addresses = await history.Where(a => a.EntityName == nameof(Person) && a.FieldName == "Email" && personRecords.Contains(a.EntityId))
                .Select(a => a.OldValue).ToListAsync();
            var ownNames = people.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var address in addresses.Concat(people.Select(p => p.Email)).Append(email).Where(e => !string.IsNullOrEmpty(e)).Distinct())
            {
                var others = (await _db.Persons.AsNoTracking().Where(p => p.CompanyId == companyId && !personIds.Contains(p.PersonId) && p.Email == address)
                    .Select(p => p.Name).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var pattern = Contains($"\"Email\":{JsonSerializer.Serialize(address)}");
                foreach (var row in await history.Where(a => a.EntityName == nameof(Person) && a.Metadata != null && EF.Functions.ILike(EF.Functions.Collate(a.Metadata, "C"), pattern, "\\")).ToListAsync())
                {
                    // A creation saved before it had an id. A numbered one is another record's and stays as it is.
                    var named = ValueOf(row.Metadata, "Name") ?? "";
                    if (row.EntityId.StartsWith('-') && (ownNames.Contains(named) || others.Count == 0)) Keep(row, theirs: true);
                }
            }

            if (email != null)
            {
                // In JSON some characters of an address are written as codes.
                var inJson = JsonSerializer.Serialize(email)[1..^1];
                var written = Contains(email);
                var coded = Contains(inJson);
                var userIds = records[nameof(CompanyUser)];
                foreach (var row in await history.Where(a =>
                    (a.OldValue != null && EF.Functions.ILike(EF.Functions.Collate(a.OldValue, "C"), written, "\\")) ||
                    (a.NewValue != null && EF.Functions.ILike(EF.Functions.Collate(a.NewValue, "C"), written, "\\")) ||
                    (a.Metadata != null && EF.Functions.ILike(EF.Functions.Collate(a.Metadata, "C"), coded, "\\")) ||
                    (a.ChangeDescription != null && EF.Functions.ILike(EF.Functions.Collate(a.ChangeDescription, "C"), written, "\\"))).ToListAsync())
                {
                    // Somebody else's record that has or had this address as its own keeps its history.
                    var another = (row.EntityName == nameof(Person) && !personRecords.Contains(row.EntityId))
                        || (row.EntityName == nameof(CompanyUser) && !userIds.Contains(row.EntityId));
                    var itsAddress = row.FieldName == "Email" || ValueOf(row.Metadata, "Email") is { Length: > 0 };
                    if (another && itsAddress && !own.Contains(row.Id)) continue;
                    Keep(row, theirs: false);
                }
            }

            var whole = email == null ? null : Whole(email);
            string? Named(string? text) => text == null || whole == null ? text : whole.Replace(text, _ => name);

            foreach (var row in rows.Values)
            {
                var fields = own.Contains(row.Id) ? Personal.GetValueOrDefault(row.EntityName) ?? Array.Empty<string>() : Array.Empty<string>();
                foreach (var field in FileFields.Where(fields.Contains))
                {
                    if (row.FieldName == field)
                    {
                        if (row.OldValue != null) file(companyId, field, row.OldValue);
                        if (row.NewValue != null) file(companyId, field, row.NewValue);
                    }
                    if (ValueOf(row.Metadata, field) is { } value) file(companyId, field, value);
                }
                if (row.FieldName != null && fields.Contains(row.FieldName))
                {
                    row.OldValue = row.OldValue == null ? null : Erased;
                    row.NewValue = row.NewValue == null ? null : Erased;
                }
                row.OldValue = Named(row.OldValue);
                row.NewValue = Named(row.NewValue);
                row.ChangeDescription = Named(row.ChangeDescription);
                row.Metadata = Named(Without(row.Metadata, fields));
            }
            await _db.SaveChangesAsync();
        }

        private static string? Without(string? metadata, string[] fields)
        {
            if (metadata == null || fields.Length == 0) return metadata;
            try
            {
                var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(metadata)!;
                return JsonSerializer.Serialize(values.ToDictionary(v => v.Key,
                    v => fields.Contains(v.Key, StringComparer.OrdinalIgnoreCase) ? (object)Erased : v.Value));
            }
            catch (JsonException)
            {
                return Erased;
            }
        }
    }
}
