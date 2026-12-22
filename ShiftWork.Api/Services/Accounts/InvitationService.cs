using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public interface IInvitationService
    {
        Task<AccountResult> InviteAsync(string companyId, ClaimsPrincipal actor, int personId, IReadOnlyCollection<int>? roleIds);
        /// <summary>For "Send invite" on the web: an invitation, or a new password for someone who already has access.</summary>
        Task<(AccountResult Result, bool IsReset)> SendAsync(string companyId, ClaimsPrincipal actor, int personId, IReadOnlyCollection<int>? roleIds);
        Task<bool> IsPendingAsync(string companyId, int personId);
        Task<AccountResult> CancelAsync(string companyId, int personId);
        Task<AccountResult> GetAsync(string token);
        Task<AccountResult> AcceptAsync(AcceptInvitationRequest request, string? address);
    }

    public class InvitationService : IInvitationService
    {
        public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

        private readonly ShiftWorkContext _db;
        private readonly TimeProvider _clock;
        private readonly IRoleGrantRule _grants;
        private readonly IActingPersonService _acting;
        private readonly IAccountService _accounts;
        private readonly IAccountEmails _emails;

        public InvitationService(ShiftWorkContext db, TimeProvider clock, IRoleGrantRule grants, IActingPersonService acting, IAccountService accounts, IAccountEmails emails)
        {
            _db = db;
            _clock = clock;
            _grants = grants;
            _acting = acting;
            _accounts = accounts;
            _emails = emails;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;

        public async Task<AccountResult> InviteAsync(string companyId, ClaimsPrincipal actor, int personId, IReadOnlyCollection<int>? roleIds)
        {
            var person = await _db.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person == null || person.Status == "Inactive") return AccountResult.Problem(404, "person_not_found");
            if (string.IsNullOrWhiteSpace(person.Email)) return AccountResult.Problem(400, "email_missing");
            if (person.AccountId != null) return AccountResult.Problem(409, "already_has_access");

            var inviter = (await _acting.ResolveAsync(actor, companyId)).CompanyUserId;
            var user = await FindUserAsync(companyId, person);
            if (inviter == null || !await _grants.CanGrantAsync(companyId, actor, roleIds) ||
                (user != null && !await _grants.CanRecoverAsync(companyId, actor, user.CompanyUserId)))
                return AccountResult.Problem(403, "more_access_than_yours");

            await CancelOpenAsync(companyId, personId);
            var (token, hash) = SecretToken.Create();
            _db.Invitations.Add(new Invitation
            {
                InvitationId = Guid.NewGuid(), CompanyId = companyId, PersonId = personId, Email = person.Email.Trim(), Hash = hash, InvitedBy = inviter,
                RoleIds = string.Join(',', (roleIds ?? Array.Empty<int>()).Distinct()), CreatedAt = Now, ExpiresAt = Now + Lifetime,
            });
            await _db.SaveChangesAsync();

            _emails.Queue(AccountEmailKind.Invite, person.Email.Trim(), person.Name, person.PreferredLanguage,
                PublicLinks.For($"auth/invitation?token={token}"), await CompanyNameAsync(companyId));
            return AccountResult.Done;
        }

        public async Task<(AccountResult Result, bool IsReset)> SendAsync(string companyId, ClaimsPrincipal actor, int personId, IReadOnlyCollection<int>? roleIds)
        {
            var person = await _db.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person?.AccountId is not { } accountId || person.Status == "Inactive") return (await InviteAsync(companyId, actor, personId, roleIds), false);

            var userId = await _db.CompanyUsers.Where(u => u.CompanyId == companyId && u.AccountId == accountId).Select(u => u.CompanyUserId).FirstOrDefaultAsync();
            if (userId != null && !await _grants.CanRecoverAsync(companyId, actor, userId)) return (AccountResult.Problem(403, "more_access_than_yours"), true);
            // To the account's own mailbox. The company can change the email on the employee record.
            var email = await _db.Users.Where(a => a.Id == accountId).Select(a => a.Email!).FirstAsync();
            await _accounts.ForgotPasswordAsync(email);
            return (AccountResult.Done, true);
        }

        public Task<bool> IsPendingAsync(string companyId, int personId)
        {
            var now = Now;
            return _db.Invitations.AnyAsync(i => i.CompanyId == companyId && i.PersonId == personId && i.AcceptedAt == null && i.CancelledAt == null && i.ExpiresAt > now);
        }

        public async Task<AccountResult> CancelAsync(string companyId, int personId)
        {
            var cancelled = await CancelOpenAsync(companyId, personId);
            await _db.SaveChangesAsync();
            return cancelled ? AccountResult.Done : AccountResult.Problem(404, "invitation_not_found");
        }

        private async Task<bool> CancelOpenAsync(string companyId, int personId)
        {
            var open = await _db.Invitations
                .Where(i => i.CompanyId == companyId && i.PersonId == personId && i.AcceptedAt == null && i.CancelledAt == null).ToListAsync();
            foreach (var invitation in open) invitation.CancelledAt = Now;
            return open.Count > 0;
        }

        private async Task<string?> CompanyNameAsync(string companyId) =>
            await _db.Companies.Where(c => c.CompanyId == companyId).Select(c => c.Name).FirstOrDefaultAsync();

        /// <summary>The older login of this employee in this company, if any.</summary>
        private Task<CompanyUser?> FindUserAsync(string companyId, Person person)
        {
            var email = person.Email.Trim().ToLower();
            return _db.CompanyUsers
                .Where(u => u.CompanyId == companyId && u.AccountId == null && (u.Email.ToLower() == email ||
                    _db.CompanyUserProfiles.Any(p => p.CompanyId == companyId && p.PersonId == person.PersonId && p.CompanyUserId == u.CompanyUserId && p.IsActive)))
                .OrderBy(u => u.Email.ToLower() == email ? 0 : 1)
                .FirstOrDefaultAsync();
        }

        /// <summary>The invitation while it is still good: open, in time, and for the email the employee has now.</summary>
        private async Task<(Invitation Invitation, Person Person)?> FindAsync(string? token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            var hash = SecretToken.Hash(token);
            var now = Now;
            var invitation = await _db.Invitations.FirstOrDefaultAsync(i => i.Hash == hash && i.AcceptedAt == null && i.CancelledAt == null && i.ExpiresAt > now);
            if (invitation == null) return null;
            var person = await _db.Persons.FirstOrDefaultAsync(p => p.CompanyId == invitation.CompanyId && p.PersonId == invitation.PersonId);
            return person == null || person.Status == "Inactive" || person.AccountId != null || !string.Equals(person.Email?.Trim(), invitation.Email, StringComparison.OrdinalIgnoreCase)
                ? null
                : (invitation, person);
        }

        public async Task<AccountResult> GetAsync(string token)
        {
            if (await FindAsync(token) is not var (invitation, person)) return AccountResult.BadLink;
            var account = await _accounts.FindByEmailAsync(invitation.Email);
            return AccountResult.Ok(new InvitationDto(await CompanyNameAsync(invitation.CompanyId) ?? "Loqzen", person.Name, invitation.Email, account?.PasswordHash != null));
        }

        public async Task<AccountResult> AcceptAsync(AcceptInvitationRequest request, string? address)
        {
            if (await FindAsync(request.Token) is not var (invitation, person)) return AccountResult.BadLink;
            var companyId = invitation.CompanyId;

            var account = await _accounts.FindByEmailAsync(invitation.Email);
            if (account?.PasswordHash != null)
            {
                var check = await _accounts.CheckPasswordAsync(account, request.Password ?? string.Empty);
                if (check != PasswordCheck.Right) return check == PasswordCheck.Locked ? AccountResult.Locked : AccountResult.WrongSignIn;
            }
            else if (PasswordRules.Problem(request.Password, invitation.Email) is { } problem)
            {
                return AccountResult.Problem(400, problem);
            }

            var user = await FindUserAsync(companyId, person);
            if (account != null && (await _db.Persons.AnyAsync(p => p.CompanyId == companyId && p.AccountId == account.Id) ||
                                    await _db.CompanyUsers.AnyAsync(u => u.CompanyId == companyId && u.AccountId == account.Id && u.Email.ToLower() != invitation.Email.ToLower())))
                return AccountResult.Problem(409, "already_in_company");
            // The account may already be this company's user, such as the owner who now also gets an employee record.
            if (account != null) user = await _db.CompanyUsers.FirstOrDefaultAsync(u => u.CompanyId == companyId && u.AccountId == account.Id) ?? user;

            if (account == null)
            {
                account = _accounts.New(invitation.Email, person.Name, person.PreferredLanguage);
                _db.Users.Add(account);
            }
            if (account.PasswordHash == null) await _accounts.SetPasswordAsync(account, request.Password!);
            account.EmailConfirmed = true; // the link arrived in this mailbox

            invitation.AcceptedAt = Now;
            person.AccountId = account.Id;
            // Phones that still have an older app sign in with this one.
            person.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            if (user == null)
            {
                user = new CompanyUser { CompanyUserId = Guid.NewGuid().ToString(), CompanyId = companyId, DisplayName = person.Name, PhotoURL = string.Empty, CreatedAt = Now };
                _db.CompanyUsers.Add(user);
            }
            if (user.Uid == null || user.Uid.StartsWith(InviteToken.Prefix) || user.Uid.StartsWith("temp_")) user.Uid = AccountService.NewUid();
            user.AccountId = account.Id;
            user.Email = account.Email!;
            user.EmailVerified = true;
            user.UpdatedAt = Now;

            await GiveRolesAsync(invitation, person.PersonId, user.CompanyUserId);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Accepted twice at the same moment.
                return AccountResult.BadLink;
            }
            return await FinishAsync(account, request, address);
        }

        private async Task<AccountResult> FinishAsync(Account account, AcceptInvitationRequest request, string? address)
        {
            var result = await _accounts.StartSessionAsync(account, request.Client, request.Device, remember: false, address);
            await _db.SaveChangesAsync();
            return result;
        }

        /// <summary>Checked again: a role the inviter can no longer give is left out.</summary>
        private async Task GiveRolesAsync(Invitation invitation, int personId, string companyUserId)
        {
            var companyId = invitation.CompanyId;
            var has = await _db.UserRoles.Where(r => r.CompanyId == companyId && r.CompanyUserId == companyUserId).Select(r => r.RoleId).ToListAsync();
            // Roles chosen in the older flow wait in the profiles until the person gets in.
            var asked = await _db.CompanyUserProfiles
                .Where(p => p.CompanyId == companyId && p.CompanyUserId == companyUserId && p.IsActive).Select(p => p.RoleId).ToListAsync();
            asked.AddRange(invitation.RoleIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
            var wanted = new List<int>();
            foreach (var id in asked.Distinct())
            {
                if (has.Contains(id)) wanted.Add(id);
                else if (invitation.InvitedBy != null && await _grants.CanUserGrantAsync(companyId, invitation.InvitedBy, new[] { id })) wanted.Add(id);
            }

            var profiles = await _db.CompanyUserProfiles.Where(p => p.CompanyId == companyId && p.CompanyUserId == companyUserId).ToListAsync();
            foreach (var id in wanted)
            {
                if (!has.Contains(id)) _db.UserRoles.Add(new UserRole { CompanyId = companyId, CompanyUserId = companyUserId, RoleId = id, CreatedAt = Now });
                var profile = profiles.FirstOrDefault(p => p.RoleId == id);
                if (profile == null)
                {
                    profile = new CompanyUserProfile { CompanyId = companyId, CompanyUserId = companyUserId, RoleId = id, AssignedBy = invitation.InvitedBy };
                    _db.CompanyUserProfiles.Add(profile);
                }
                profile.PersonId = personId;
                profile.IsActive = true;
                profile.AssignedAt = Now;
            }
        }
    }
}
