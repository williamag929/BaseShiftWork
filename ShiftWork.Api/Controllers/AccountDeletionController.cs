using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services.Accounts;

namespace ShiftWork.Api.Controllers
{
    /// <summary>The signed-in account deletes itself. No company permission: it is every person's own.</summary>
    [ApiController]
    [Authorize]
    [Route("api/auth/account")]
    public class AccountDeletionController : ControllerBase
    {
        private readonly IAccountDeletionService _deletion;

        public AccountDeletionController(IAccountDeletionService deletion) => _deletion = deletion;

        private IActionResult Answer(AccountResult result) => result.Body == null ? StatusCode(result.Status) : StatusCode(result.Status, result.Body);

        [HttpGet("deletion")]
        public async Task<IActionResult> Preview() =>
            UserClaims.AccountId(User) is { } id ? Answer(await _deletion.PreviewAsync(id)) : Unauthorized();

        [HttpPost("delete")]
        [EnableRateLimiting(RateLimitPolicies.AccountSignIn)]
        public async Task<IActionResult> Delete([FromBody] DeleteAccountRequest request)
        {
            if (UserClaims.AccountId(User) is not { } id) return Unauthorized();
            var result = await _deletion.DeleteAsync(id, request.Password ?? string.Empty, request.Code);
            if (result.Status == 204) WebSessionCookie.Clear(Response);
            return Answer(result);
        }
    }
}
