using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public interface IAccountService
    {
        Task<AccountResult> SignUpAsync(SignUpRequest request);
        Task<AccountResult> SignInAsync(SignInRequest request, string? address);
        Task<AccountResult> ForgotPasswordAsync(string email);
        Task<AccountResult> ResetPasswordAsync(string token, string password);
        Task<AccountResult> ChangePasswordAsync(Guid accountId, Guid? sessionId, string current, string password);
        /// <summary>With a client, whoever just chose the password also gets in, without typing it again.</summary>
        Task<AccountResult> VerifyEmailAsync(string token, string? password, string? client = null, string? device = null, string? address = null);
        Task<AccountResult> ResendVerificationAsync(string email);
        Task<AccountResult> MeAsync(Guid accountId);

        Task<Account?> FindByEmailAsync(string email);
        Task<PasswordCheck> CheckPasswordAsync(Account account, string password);

        /// <summary>Counts a second-step code like a password, so guessing codes locks the account too.</summary>
        Task<PasswordCheck> CountCodeAsync(Account account, bool right);

        /// <summary>A new account, not saved yet.</summary>
        Account New(string email, string displayName, string? language);

        /// <summary>Not saved yet. Installed phone apps use the new password from then on too.</summary>
        Task SetPasswordAsync(Account account, string password);

        /// <summary>Starts the session, or asks for the code when the account has a second step.</summary>
        Task<AccountResult> StartSessionAsync(Account account, string? client, string? device, bool remember, string? address);
        void Record(Account? account, string email, string result, string? device, string? address);
    }

    public class AccountService : IAccountService
    {
        // A real hash of a random password: an unknown email costs the same time as a known one.
        private static readonly string FakeHash = new AccountPasswordHasher().HashPassword(new Account(), SecretToken.Create().Token);

        private readonly ShiftWorkContext _db;
        private readonly TimeProvider _clock;
        private readonly IPasswordHasher<Account> _hasher;
        private readonly IAccountTokenService _tokens;
        private readonly IAccountSessionService _sessions;
        private readonly IAccountEmails _emails;
        private readonly ICompanyRegistrationService _companies;
        private readonly UnknownEmailLock _unknown;

        public AccountService(ShiftWorkContext db, TimeProvider clock, IPasswordHasher<Account> hasher, IAccountTokenService tokens,
            IAccountSessionService sessions, IAccountEmails emails, ICompanyRegistrationService companies, UnknownEmailLock unknown)
        {
            _db = db;
            _clock = clock;
            _hasher = hasher;
            _tokens = tokens;
            _sessions = sessions;
            _emails = emails;
            _companies = companies;
            _unknown = unknown;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;
        private static string Normal(string? email) => (email ?? string.Empty).Trim().ToUpperInvariant();

        public Task<Account?> FindByEmailAsync(string email)
        {
            var normal = Normal(email);
            return _db.Users.FirstOrDefaultAsync(a => a.NormalizedEmail == normal);
        }

        public Account New(string email, string displayName, string? language)
        {
            email = email.Trim();
            return new Account
            {
                Id = Guid.NewGuid(),
                Email = email,
                UserName = email,
                NormalizedEmail = Normal(email),
                NormalizedUserName = Normal(email),
                DisplayName = displayName.Trim(),
                PreferredLanguage = NotificationLocalizer.Normalize(language),
                CreatedAt = Now,
                SecurityStamp = Guid.NewGuid().ToString(),
            };
        }

        public async Task SetPasswordAsync(Account account, string password)
        {
            account.PasswordHash = _hasher.HashPassword(account, password);
            account.MustResetPassword = false;
            account.AccessFailedCount = 0;
            account.LockoutRound = 0;
            account.LockoutEnd = null;
            account.ConcurrencyStamp = Guid.NewGuid().ToString();

            // One way only: a phone password never reaches the account. See AuthController.AcceptInvite.
            foreach (var person in await _db.Persons.Where(p => p.AccountId == account.Id && p.PasswordHash != null && p.PasswordHash != "").ToListAsync())
                person.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
        }

        // ── Sign up ──────────────────────────────────────────────────────────

        /// <summary>
        /// The password is chosen when the email is confirmed, not here. Otherwise someone could sign up with
        /// another person's email and wait for them to confirm it.
        /// </summary>
        public async Task<AccountResult> SignUpAsync(SignUpRequest request)
        {
            if (!IsEmail(request.Email) || !IsEmail(request.CompanyEmail) || Missing(request.DisplayName, 200) || Missing(request.CompanyName, 200) || Missing(request.TimeZone, 100))
                return AccountResult.Problem(400, "missing_fields");
            if (!LineupTime.TryResolve(request.TimeZone.Trim(), out _)) return AccountResult.Problem(400, "invalid_time_zone");
            var account = await FindByEmailAsync(request.Email);
            if (account != null && (account.PasswordHash != null || account.MustResetPassword))
            {
                var since = Now - AccountTokenService.Recent;
                if (!await _db.SignInEvents.AnyAsync(e => e.AccountId == account.Id && e.Result == "sign_up_again" && e.At > since))
                {
                    Record(account, account.Email!, "sign_up_again", null, null);
                    await _db.SaveChangesAsync();
                    _emails.Queue(AccountEmailKind.AlreadyRegistered, account, PublicLinks.For("auth/forgot-password"));
                }
                return AccountResult.Accepted;
            }
            // While the link just sent is good, nobody else can cancel it or change the company it creates.
            if (account != null && await _tokens.WasSentRecentlyAsync(account.Id, TokenPurpose.Verify)) return AccountResult.Accepted;
            if (account == null)
            {
                account = New(request.Email, request.DisplayName, request.Language);
                _db.Users.Add(account);
            }
            account.PendingCompany = JsonSerializer.Serialize(new NewCompany(request.CompanyName.Trim(), request.CompanyEmail.Trim(), request.CompanyPhone, request.TimeZone, request.OwnerIsEmployee));
            try
            {
                await SendVerificationAsync(account);
            }
            catch (DbUpdateException)
            {
                // Signed up twice at the same moment. The other one sent the email.
            }
            return AccountResult.Accepted;
        }

        private async Task SendVerificationAsync(Account account) =>
            _emails.Queue(AccountEmailKind.Verify, account, Link("auth/verify-email", await _tokens.CreateAsync(account.Id, TokenPurpose.Verify)));

        private static string Link(string path, string token) => PublicLinks.For($"{path}?token={token}");

        public async Task<AccountResult> VerifyEmailAsync(string token, string? password, string? client = null, string? device = null, string? address = null)
        {
            var found = await _tokens.FindAsync(token, TokenPurpose.Verify);
            if (found == null)
            {
                // The reply to the first time can be lost. A link spent without confirming stays "not valid".
                var spent = await _tokens.FindSpentAsync(token, TokenPurpose.Verify);
                return spent?.Account is { EmailConfirmed: true, PasswordHash: not null }
                    ? AccountResult.Problem(409, "already_confirmed")
                    : AccountResult.BadLink;
            }
            var account = found.Account;
            if (account.PasswordHash == null)
            {
                if (password == null) return AccountResult.Problem(400, "password_required");
                if (PasswordRules.Problem(password, account.Email!) is { } problem) return AccountResult.Problem(400, problem);
            }
            // A link alone never opens a session: the password has to be new, chosen here.
            var chosen = account.PasswordHash == null ? password : null;
            var result = await MailboxProvenAsync(found, chosen);
            if (result.Status != 204 || chosen == null || client == null) return result;
            result = await StartSessionAsync(account, client, device, remember: false, address);
            await _db.SaveChangesAsync();
            return result;
        }

        /// <summary>The person opened a link sent to this email. Everything that waited for it happens together.</summary>
        private async Task<AccountResult> MailboxProvenAsync(AccountToken token, string? password)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            if (!await _tokens.UseAsync(token)) return AccountResult.BadLink;
            var account = token.Account;
            // Said here and not when signing up, where anybody could ask which companies use Loqzen.
            if (account.PendingCompany is { } wanted && await CompanyEmailTakenAsync(JsonSerializer.Deserialize<NewCompany>(wanted)!.Email))
            {
                await transaction.CommitAsync(); // the link is spent, so they can sign up again at once
                return AccountResult.Problem(409, "company_email_taken");
            }
            if (password != null) await SetPasswordAsync(account, password);
            account.EmailConfirmed = true;
            if (account.PendingCompany is { } pending)
            {
                await _companies.CreateAsync(JsonSerializer.Deserialize<NewCompany>(pending)!, new NewOwner(NewUid(), account.Email!, account.DisplayName, true, account.Id));
                account.PendingCompany = null;
            }
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return AccountResult.Done;
        }

        private Task<bool> CompanyEmailTakenAsync(string email) => _db.Companies.AnyAsync(c => c.Email == email);

        public static string NewUid() => $"acc_{Guid.NewGuid():N}";

        public async Task<AccountResult> ResendVerificationAsync(string email)
        {
            var account = await FindByEmailAsync(email);
            if (account is { EmailConfirmed: false } && !await _tokens.WasSentRecentlyAsync(account.Id, TokenPurpose.Verify)) await SendVerificationAsync(account);
            return AccountResult.Accepted;
        }

        // ── Sign in ──────────────────────────────────────────────────────────

        public async Task<AccountResult> SignInAsync(SignInRequest request, string? address)
        {
            var email = request.Email?.Trim() ?? string.Empty;
            var password = request.Password ?? string.Empty;
            if (password.Length > PasswordRules.MaximumLength) return AccountResult.WrongSignIn;

            var account = await FindByEmailAsync(email);
            if (account?.PasswordHash == null)
            {
                _hasher.VerifyHashedPassword(new Account(), FakeHash, password);
                if (_unknown.IsLocked(email)) return AccountResult.Locked;
                _unknown.Failed(email);
                Record(account, email, account == null ? "unknown" : "no_password", request.Device, address);
                if (account is { MustResetPassword: true } && !await _tokens.WasSentRecentlyAsync(account.Id, TokenPurpose.Create))
                    _emails.Queue(AccountEmailKind.CreatePassword, account, Link("auth/create-password", await _tokens.CreateAsync(account.Id, TokenPurpose.Create)));
                await _db.SaveChangesAsync();
                return AccountResult.WrongSignIn;
            }

            var check = await CheckPasswordAsync(account, password);
            if (check != PasswordCheck.Right)
            {
                Record(account, email, check == PasswordCheck.Locked ? "locked" : "wrong_password", request.Device, address);
                await _db.SaveChangesAsync();
                return check == PasswordCheck.Locked ? AccountResult.Locked : AccountResult.WrongSignIn;
            }

            // Accounts made from an older login keep their password; the email is confirmed along the way.
            if (!account.EmailConfirmed && !await _tokens.WasSentRecentlyAsync(account.Id, TokenPurpose.Verify)) await SendVerificationAsync(account);
            return await StartSessionAsync(account, request.Client, request.Device, request.Remember, address);
        }

        public async Task<AccountResult> StartSessionAsync(Account account, string? client, string? device, bool remember, string? address)
        {
            if (account.TwoFactorEnabled)
            {
                var ticket = await _tokens.CreateAsync(account.Id, TokenPurpose.SecondStep, JsonSerializer.Serialize(new SecondStepTicket(client, device, remember)));
                return AccountResult.Ok(new SecondStepNeeded(ticket));
            }
            Record(account, account.Email!, "ok", device, address);
            return AccountResult.Ok(await _sessions.StartAsync(account, client ?? AccountClients.Phone, device, remember));
        }

        public void Record(Account? account, string email, string result, string? device, string? address)
        {
            static string? Cut(string? text, int length) => text?.Length > length ? text[..length] : text;
            _db.SignInEvents.Add(new SignInEvent { AccountId = account?.Id, Email = Cut(email, 256)!, Result = result, Device = Cut(device, 100), Address = Cut(address, 64), At = Now });
        }

        public async Task<PasswordCheck> CheckPasswordAsync(Account account, string password)
        {
            var result = _hasher.VerifyHashedPassword(account, account.PasswordHash ?? FakeHash, password);
            var right = account.PasswordHash != null && result != PasswordVerificationResult.Failed;
            // With a second step the password is half the way: only the code clears the failures.
            return await CountAsync(account, right, clear: !account.TwoFactorEnabled, newHash: right && result == PasswordVerificationResult.SuccessRehashNeeded ? _hasher.HashPassword(account, password) : null);
        }

        public Task<PasswordCheck> CountCodeAsync(Account account, bool right) => CountAsync(account, right, clear: true, newHash: null);

        /// <summary>Many guesses at once must count one by one, so every change moves the stamp and a clash starts over.</summary>
        private async Task<PasswordCheck> CountAsync(Account account, bool right, bool clear, string? newHash)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                if (account.LockoutEnd > _clock.GetUtcNow()) return PasswordCheck.Locked;
                var locked = false;
                if (right)
                {
                    clear = clear && (account.AccessFailedCount > 0 || account.LockoutRound > 0);
                    if (!clear && newHash == null) return PasswordCheck.Right;
                    if (newHash != null) account.PasswordHash = newHash;
                    if (clear)
                    {
                        account.AccessFailedCount = 0;
                        account.LockoutRound = 0;
                        account.LockoutEnd = null;
                    }
                }
                else if (++account.AccessFailedCount >= SignInLock.Limit)
                {
                    account.LockoutEnd = _clock.GetUtcNow() + SignInLock.Duration(account.LockoutRound++);
                    account.AccessFailedCount = 0;
                    locked = true;
                }
                account.ConcurrencyStamp = Guid.NewGuid().ToString();
                try
                {
                    await _db.SaveChangesAsync();
                    if (locked) _emails.Queue(AccountEmailKind.Locked, account);
                    return right ? PasswordCheck.Right : PasswordCheck.Wrong;
                }
                catch (DbUpdateConcurrencyException)
                {
                    await _db.Entry(account).ReloadAsync();
                }
            }
            return PasswordCheck.Locked;
        }

        // ── Passwords ────────────────────────────────────────────────────────

        public async Task<AccountResult> ForgotPasswordAsync(string email)
        {
            var account = await FindByEmailAsync(email);
            if (account != null && !await _tokens.WasSentRecentlyAsync(account.Id, TokenPurpose.Reset))
                _emails.Queue(AccountEmailKind.Reset, account, Link("auth/reset-password", await _tokens.CreateAsync(account.Id, TokenPurpose.Reset)));
            return AccountResult.Accepted;
        }

        public async Task<AccountResult> ResetPasswordAsync(string token, string password)
        {
            var found = await _tokens.FindAsync(token, TokenPurpose.Reset, TokenPurpose.Create);
            if (found == null) return AccountResult.BadLink;
            if (PasswordRules.Problem(password, found.Account.Email!) is { } problem) return AccountResult.Problem(400, problem);

            var result = await MailboxProvenAsync(found, password);
            if (result.Status != 204) return result;
            await _sessions.EndAllAsync(found.AccountId, "password_reset");
            _emails.Queue(AccountEmailKind.PasswordChanged, found.Account);
            return result;
        }

        public async Task<AccountResult> ChangePasswordAsync(Guid accountId, Guid? sessionId, string current, string password)
        {
            var account = await _db.Users.FindAsync(accountId);
            if (account == null) return AccountResult.WrongSignIn;
            if (PasswordRules.Problem(password, account.Email!) is { } problem) return AccountResult.Problem(400, problem);

            var check = await CheckPasswordAsync(account, current ?? string.Empty);
            // Not 401: clients would take it for an ended session.
            if (check != PasswordCheck.Right) return check == PasswordCheck.Locked ? AccountResult.Locked : AccountResult.Problem(403, "wrong_password");

            await SetPasswordAsync(account, password);
            await _db.SaveChangesAsync();
            await _sessions.EndAllAsync(accountId, "password_changed", except: sessionId);
            _emails.Queue(AccountEmailKind.PasswordChanged, account);
            return AccountResult.Done;
        }

        // ── Me ───────────────────────────────────────────────────────────────

        public async Task<AccountResult> MeAsync(Guid accountId)
        {
            var account = await _db.Users.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId);
            if (account == null) return AccountResult.WrongSignIn;

            var users = await _db.CompanyUsers.AsNoTracking().Where(u => u.AccountId == accountId)
                .Select(u => new { u.CompanyId, u.CompanyUserId, u.IsActive }).ToListAsync();
            var people = await _db.Persons.AsNoTracking().Where(p => p.AccountId == accountId)
                .Select(p => new { p.CompanyId, p.PersonId, Active = p.Status != "Inactive" }).ToListAsync();

            // The same rule as AccountClaimsTransformation: blocked on either side is out.
            var blocked = users.Where(u => !u.IsActive).Select(u => u.CompanyId).Concat(people.Where(p => !p.Active).Select(p => p.CompanyId)).ToHashSet();
            var ids = users.Select(u => u.CompanyId).Concat(people.Select(p => p.CompanyId)).Where(id => !blocked.Contains(id)).Distinct().ToList();
            var names = await _db.Companies.AsNoTracking().Where(c => ids.Contains(c.CompanyId)).ToDictionaryAsync(c => c.CompanyId, c => c.Name);
            var userIds = users.Select(u => u.CompanyUserId).ToList();
            var roles = await _db.UserRoles.AsNoTracking().Where(r => userIds.Contains(r.CompanyUserId)).Select(r => new { r.CompanyId, r.Role.Name }).ToListAsync();

            var companies = ids.Where(names.ContainsKey).OrderBy(id => names[id]).Select(id => new MyCompanyDto(id, names[id],
                roles.Where(r => r.CompanyId == id).Select(r => r.Name).Distinct().Order().ToList(),
                people.FirstOrDefault(p => p.CompanyId == id)?.PersonId)).ToList();
            return AccountResult.Ok(new MeDto(account.Id, account.Email!, account.EmailConfirmed, account.DisplayName, account.PreferredLanguage, account.TwoFactorEnabled,
                companies.Any(c => c.Roles.Contains(RoleSeedService.AdminRoleName)), companies));
        }

        private static bool IsEmail(string? text) =>
            !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= 254 && System.Net.Mail.MailAddress.TryCreate(text.Trim(), out var address) && address.Address == text.Trim();

        private static bool Missing(string? text, int maximum) => string.IsNullOrWhiteSpace(text) || text.Length > maximum;
    }

    public record SecondStepTicket(string? Client, string? Device, bool Remember);
}
