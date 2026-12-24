using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}")]
    public class SiteAccessController : ControllerBase
    {
        private readonly ISiteAccessService _access;

        public SiteAccessController(ISiteAccessService access) => _access = access;

        [HttpGet("users/me/sites")]
        [Authorize]
        public async Task<ActionResult<MySitesDto>> Mine(string companyId) => await _access.MineAsync(companyId, HttpContext.SiteScope());

        [HttpGet("site-access")]
        [Authorize(Policy = "company-users.roles.update")]
        public async Task<ActionResult<IReadOnlyList<SiteAccessDto>>> List(string companyId) => await _access.ListAsync(companyId);

        [HttpPut("site-access/{uid}")]
        [Authorize(Policy = "company-users.roles.update")]
        public async Task<IActionResult> Replace(string companyId, string uid, [FromBody] SiteAccessUpdateDto update) =>
            await _access.ReplaceAsync(companyId, uid, update.SiteIds) switch
            {
                SiteAccessResult.Saved => Ok(new { uid }),
                SiteAccessResult.NoSuchMember => NotFound(),
                _ => BadRequest(new { code = "not_in_company", message = "That site is not in this company." }),
            };
    }
}
