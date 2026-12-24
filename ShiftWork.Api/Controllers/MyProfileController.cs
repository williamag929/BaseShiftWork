using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using System;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    /// <summary>The signed-in person's own record. Who that is comes from the session, never from the request.</summary>
    [ApiController]
    [Route("api/companies/{companyId}/my-profile")]
    public class MyProfileController : ControllerBase
    {
        private readonly IMyProfileService _profile;
        private readonly IActingPersonService _actingPerson;
        private readonly IMemoryCache _cache;

        private readonly IAuthorizationService _authorization;

        public MyProfileController(IMyProfileService profile, IActingPersonService actingPerson, IMemoryCache cache, IAuthorizationService authorization)
        {
            _authorization = authorization;
            _profile = profile;
            _actingPerson = actingPerson;
            _cache = cache;
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Get(string companyId)
        {
            var person = (await _actingPerson.ResolveAsync(User, companyId)).PersonId;
            return person is { } id && await _profile.GetAsync(companyId, id) is { } mine
                ? Ok(mine with { CanEditName = await MayRenameAsync() })
                : NotFound();
        }

        [HttpPatch]
        [Authorize]
        public async Task<IActionResult> Patch(string companyId, [FromBody] MyProfileChangesDto changes)
        {
            var person = (await _actingPerson.ResolveAsync(User, companyId)).PersonId;
            if (person is not { } id) return NotFound();
            try
            {
                var mayRename = await MayRenameAsync();
                if (await _profile.UpdateAsync(companyId, id, changes, mayRename) is not { } saved) return NotFound();
                _cache.Remove($"people_{companyId}");
                _cache.Remove($"person_{companyId}_{id}");
                return Ok(saved with { CanEditName = mayRename });
            }
            catch (NameLockedException ex)
            {
                return StatusCode(403, new { code = "name_locked", message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        private async Task<bool> MayRenameAsync() =>
            (await _authorization.AuthorizeAsync(User, HttpContext, "people.update")).Succeeded;
    }
}
