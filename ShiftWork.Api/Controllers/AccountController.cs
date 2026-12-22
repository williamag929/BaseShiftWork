using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services.Accounts;

namespace ShiftWork.Api.Controllers
{
    /// <summary>Loqzen's own accounts. The older routes of api/auth stay in AuthController until every app has moved.</summary>
    [ApiController]
    [Authorize]
    [Route("api/auth")]
    public class AccountController : ControllerBase
    {
        private readonly IAccountService _accounts;
        private readonly IAccountSessionService _sessions;
        private readonly ISecondStepService _secondStep;
        private readonly IInvitationService _invitations;
        private readonly IHostEnvironment _environment;

        public AccountController(IAccountService accounts, IAccountSessionService sessions, ISecondStepService secondStep, IInvitationService invitations, IHostEnvironment environment)
        {
            _accounts = accounts;
            _sessions = sessions;
            _secondStep = secondStep;
            _invitations = invitations;
            _environment = environment;
        }

        private IActionResult Answer(AccountResult result) =>
            result.Body == null ? StatusCode(result.Status) : StatusCode(result.Status, result.Body is SessionTokens tokens ? ForClient(tokens) : result.Body);

        /// <summary>A browser never sees its renewal token in an answer.</summary>
        private object ForClient(SessionTokens tokens)
        {
            if (tokens.Client != AccountClients.Web) return tokens;
            WebSessionCookie.Write(Response, tokens);
            return new WebSession(tokens.AccessToken, tokens.AccessExpiresAt, tokens.SessionExpiresAt);
        }

        private string? Address => ClientAddress.IsShared(HttpContext) ? null : ClientAddress.Of(HttpContext);

        /// <summary>For signed-in routes. The older logins have no account, so they can't use these.</summary>
        private async Task<IActionResult> Own(Func<Guid, Task<AccountResult>> action) =>
            UserClaims.AccountId(User) is { } id ? Answer(await action(id)) : Unauthorized();

        [HttpPost("sign-up")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountEmail)]
        public async Task<IActionResult> SignUp([FromBody] SignUpRequest request) => Answer(await _accounts.SignUpAsync(request));

        [HttpPost("sign-in")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public async Task<IActionResult> SignIn([FromBody] SignInRequest request)
        {
            // At another address the first reload couldn't renew, so it is better to say so now.
            if (request.Client == AccountClients.Web && !WebSessionCookie.SameOrigin(Request, _environment.IsDevelopment()))
                return StatusCode(403, new AccountError("other_address"));
            return Answer(await _accounts.SignInAsync(request, Address));
        }

        [HttpPost("sign-in/code")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public async Task<IActionResult> SignInCode([FromBody] SignInCodeRequest request) => Answer(await _secondStep.SignInAsync(request.Ticket, request.Code, Address));

        [HttpPost("renew")]
        [AllowAnonymous]
        public async Task<IActionResult> Renew([FromBody] RenewRequest request)
        {
            if (!string.IsNullOrEmpty(request.RenewalToken))
                return await _sessions.RenewAsync(request.RenewalToken, fromCookie: false) is { } phone ? Ok(phone) : Unauthorized();

            if (WebSessionCookie.Read(Request) is not { } cookie) return Unauthorized();
            if (!WebSessionCookie.SameOrigin(Request, _environment.IsDevelopment())) return StatusCode(403);
            if (await _sessions.RenewAsync(cookie, fromCookie: true) is { } tokens) return Ok(ForClient(tokens));
            WebSessionCookie.Clear(Response);
            return Unauthorized();
        }

        [HttpPost("sign-out")]
        public Task<IActionResult> EndCurrentSession() => Own(async id =>
        {
            if (UserClaims.SessionId(User) is { } session) await _sessions.EndAsync(id, session, "signed_out");
            WebSessionCookie.Clear(Response);
            return AccountResult.Done;
        });

        [HttpGet("me")]
        public Task<IActionResult> Me() => Own(_accounts.MeAsync);

        [HttpPost("password/forgot")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountEmail)]
        public async Task<IActionResult> ForgotPassword([FromBody] EmailRequest request) => Answer(await _accounts.ForgotPasswordAsync(request.Email));

        [HttpPost("password/reset")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request) => Answer(await _accounts.ResetPasswordAsync(request.Token, request.Password));

        [HttpPost("password/change")]
        public Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request) =>
            Own(id => _accounts.ChangePasswordAsync(id, UserClaims.SessionId(User), request.Current, request.Password));

        [HttpPost("email/verify")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request) => Answer(await _accounts.VerifyEmailAsync(request.Token, request.Password, request.Client, request.Device, Address));

        [HttpPost("email/resend")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountEmail)]
        public async Task<IActionResult> ResendVerification([FromBody] EmailRequest request) => Answer(await _accounts.ResendVerificationAsync(request.Email));

        [HttpGet("sessions")]
        public Task<IActionResult> Sessions() => Own(async id => AccountResult.Ok(await _sessions.ListAsync(id, UserClaims.SessionId(User))));

        [HttpDelete("sessions/{sessionId:guid}")]
        public Task<IActionResult> EndSession(Guid sessionId) => Own(async id =>
            await _sessions.EndAsync(id, sessionId, "ended_by_owner") ? AccountResult.Done : AccountResult.Problem(404, "session_not_found"));

        [HttpDelete("sessions")]
        public Task<IActionResult> EndAllSessions() => Own(async id =>
        {
            await _sessions.EndAllAsync(id, "ended_by_owner");
            return AccountResult.Done;
        });

        [HttpPost("second-step/start")]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public Task<IActionResult> StartSecondStep([FromBody] PasswordRequest request) => Own(id => _secondStep.StartAsync(id, request.Password));

        [HttpPost("second-step/confirm")]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public Task<IActionResult> ConfirmSecondStep([FromBody] CodeRequest request) => Own(id => _secondStep.ConfirmAsync(id, UserClaims.SessionId(User), request.Code));

        [HttpPost("second-step/disable")]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public Task<IActionResult> DisableSecondStep([FromBody] DisableSecondStepRequest request) => Own(id => _secondStep.DisableAsync(id, request.Password, request.Code));

        [HttpGet("invitations/{token}")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public async Task<IActionResult> GetInvitation(string token) => Answer(await _invitations.GetAsync(token));

        [HttpPost("invitations/accept")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public async Task<IActionResult> AcceptInvitation([FromBody] AcceptInvitationRequest request) => Answer(await _invitations.AcceptAsync(request, Address));
    }
}
