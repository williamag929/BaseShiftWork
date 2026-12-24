using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public interface ISecondStepService
    {
        Task<AccountResult> StartAsync(Guid accountId, string password);
        Task<AccountResult> ConfirmAsync(Guid accountId, Guid? sessionId, string code);
        Task<AccountResult> DisableAsync(Guid accountId, string password, string code);
        Task<AccountResult> SignInAsync(string ticket, string code, string? address);

        /// <summary>
        /// For what can't be undone: the password again, and the code when the second step is on. Null when
        /// both are right.
        /// </summary>
        Task<AccountResult?> VerifyOwnerAsync(Account account, string? password, string? code);
    }

    /// <summary>Codes from an authenticator app. Identity makes and checks them.</summary>
    public class SecondStepService : ISecondStepService
    {
        private const int Tries = 5;

        private readonly UserManager<Account> _users;
        private readonly ShiftWorkContext _db;
        private readonly IAccountService _accounts;
        private readonly IAccountTokenService _tokens;
        private readonly IAccountSessionService _sessions;

        public SecondStepService(UserManager<Account> users, ShiftWorkContext db, IAccountService accounts, IAccountTokenService tokens, IAccountSessionService sessions)
        {
            _users = users;
            _db = db;
            _accounts = accounts;
            _tokens = tokens;
            _sessions = sessions;
        }

        public async Task<AccountResult> StartAsync(Guid accountId, string password)
        {
            var account = await _db.Users.FindAsync(accountId);
            if (account == null) return AccountResult.WrongSignIn;
            if (account.TwoFactorEnabled) return AccountResult.Problem(409, "already_on");
            // A borrowed session, or an account whose mailbox nobody proved, must not lock the owner out.
            if (!account.EmailConfirmed) return AccountResult.Problem(409, "email_not_verified");
            var check = await _accounts.CheckPasswordAsync(account, password ?? string.Empty);
            if (check != PasswordCheck.Right) return check == PasswordCheck.Locked ? AccountResult.Locked : AccountResult.Problem(403, "wrong_password");
            await _users.ResetAuthenticatorKeyAsync(account);
            var secret = await _users.GetAuthenticatorKeyAsync(account);
            return AccountResult.Ok(new SecondStepSetup(secret!, $"otpauth://totp/Loqzen:{Uri.EscapeDataString(account.Email!)}?secret={secret}&issuer=Loqzen&digits=6"));
        }

        public async Task<AccountResult> ConfirmAsync(Guid accountId, Guid? sessionId, string code)
        {
            var account = await _db.Users.FindAsync(accountId);
            if (account == null) return AccountResult.WrongSignIn;
            if (account.TwoFactorEnabled) return AccountResult.Problem(409, "already_on");
            if (!await CodeIsRightAsync(account, code, allowRecovery: false)) return AccountResult.Problem(400, "wrong_code");
            await _users.SetTwoFactorEnabledAsync(account, true);
            var codes = await _users.GenerateNewTwoFactorRecoveryCodesAsync(account, 10);
            await _sessions.EndAllAsync(accountId, "second_step_on", except: sessionId);
            return AccountResult.Ok(new RecoveryCodes(codes!.ToList()));
        }

        public async Task<AccountResult> DisableAsync(Guid accountId, string password, string code)
        {
            var account = await _db.Users.FindAsync(accountId);
            if (account == null) return AccountResult.WrongSignIn;
            if (!account.TwoFactorEnabled) return AccountResult.Problem(409, "already_off");
            var check = await _accounts.CheckPasswordAsync(account, password ?? string.Empty);
            if (check == PasswordCheck.Locked) return AccountResult.Locked;
            if (check == PasswordCheck.Wrong) return AccountResult.Problem(403, "wrong_password");
            check = await _accounts.CountCodeAsync(account, await CodeIsRightAsync(account, code, allowRecovery: true));
            if (check != PasswordCheck.Right) return check == PasswordCheck.Locked ? AccountResult.Locked : AccountResult.Problem(400, "wrong_code");
            await _users.SetTwoFactorEnabledAsync(account, false);
            await _users.ResetAuthenticatorKeyAsync(account);
            return AccountResult.Done;
        }

        public async Task<AccountResult?> VerifyOwnerAsync(Account account, string? password, string? code)
        {
            var check = await _accounts.CheckPasswordAsync(account, password ?? string.Empty);
            if (check == PasswordCheck.Locked) return AccountResult.Locked;
            if (check == PasswordCheck.Wrong) return AccountResult.Problem(403, "wrong_password");
            if (!account.TwoFactorEnabled) return null;
            if (string.IsNullOrWhiteSpace(code)) return AccountResult.Problem(400, "code_required");
            check = await _accounts.CountCodeAsync(account, await CodeIsRightAsync(account, code, allowRecovery: true));
            if (check == PasswordCheck.Right) return null;
            return check == PasswordCheck.Locked ? AccountResult.Locked : AccountResult.Problem(400, "wrong_code");
        }

        public async Task<AccountResult> SignInAsync(string ticket, string code, string? address)
        {
            var found = await _tokens.FindAsync(ticket, TokenPurpose.SecondStep);
            if (found == null || found.Tries >= Tries) return AccountResult.Problem(401, "ticket_expired");

            // Counted before looking at the code, so many guesses at once don't share one try.
            found.Tries++;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return AccountResult.Problem(400, "wrong_code");
            }

            var account = found.Account;
            var data = JsonSerializer.Deserialize<SecondStepTicket>(found.Data!)!;
            var check = await _accounts.CountCodeAsync(account, await CodeIsRightAsync(account, code, allowRecovery: true));
            if (check != PasswordCheck.Right)
            {
                _accounts.Record(account, account.Email!, check == PasswordCheck.Locked ? "locked" : "wrong_code", data.Device, address);
                await _db.SaveChangesAsync();
                return check == PasswordCheck.Locked ? AccountResult.Locked : AccountResult.Problem(400, "wrong_code");
            }
            if (!await _tokens.UseAsync(found)) return AccountResult.Problem(401, "ticket_expired");
            _accounts.Record(account, account.Email!, "ok", data.Device, address);
            return AccountResult.Ok(await _sessions.StartAsync(account, data.Client ?? AccountClients.Phone, data.Device, data.Remember));
        }

        private async Task<bool> CodeIsRightAsync(Account account, string? code, bool allowRecovery)
        {
            code = (code ?? string.Empty).Replace(" ", "").Trim();
            if (code.Length == 6 && code.All(char.IsAsciiDigit))
            {
                // A code lives a few minutes. Whoever sees it typed must not be able to type it again.
                var hash = SecretToken.Hash($"{account.Id}:{code}");
                if (account.LastCodeHash == hash || !await _users.VerifyTwoFactorTokenAsync(account, TokenOptions.DefaultAuthenticatorProvider, code)) return false;
                account.LastCodeHash = hash;
                account.ConcurrencyStamp = Guid.NewGuid().ToString();
                try
                {
                    await _db.SaveChangesAsync();
                    return true;
                }
                catch (DbUpdateConcurrencyException)
                {
                    await _db.Entry(account).ReloadAsync();
                    return false;
                }
            }
            return allowRecovery && code.Length > 6 && (await _users.RedeemTwoFactorRecoveryCodeAsync(account, code)).Succeeded;
        }
    }
}
