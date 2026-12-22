using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services.Accounts;

namespace ShiftWork.Api.Controllers
{
    /// <summary>Invites an employee to their own account. The answer never has the link: it only goes by email.</summary>
    [ApiController]
    [Route("api/companies/{companyId}/people/{personId:int}/invitation")]
    public class InvitationsController : ControllerBase
    {
        private readonly IInvitationService _invitations;
        public InvitationsController(IInvitationService invitations) => _invitations = invitations;

        private IActionResult Answer(AccountResult result) => result.Body == null ? StatusCode(result.Status) : StatusCode(result.Status, result.Body);

        [HttpPost]
        [Authorize(Policy = "people.update")]
        public async Task<IActionResult> Invite(string companyId, int personId, [FromBody] InvitePersonRequest request) =>
            Answer(await _invitations.InviteAsync(companyId, User, personId, request.RoleIds));

        [HttpDelete]
        [Authorize(Policy = "people.update")]
        public async Task<IActionResult> Cancel(string companyId, int personId) => Answer(await _invitations.CancelAsync(companyId, personId));
    }
}
