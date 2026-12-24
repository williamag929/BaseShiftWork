using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    /// <summary>The offers made to the signed-in person. Who they are comes from the session, never from the request.</summary>
    [ApiController]
    [Route("api/companies/{companyId}/shift-offers")]
    public class ShiftOffersController : ControllerBase
    {
        private readonly IShiftOfferService _offers;
        private readonly IActingPersonService _acting;

        public ShiftOffersController(IShiftOfferService offers, IActingPersonService acting)
        {
            _offers = offers;
            _acting = acting;
        }

        [HttpGet]
        [Authorize(Policy = PermissionSeedService.AnswerShiftOffers)]
        public async Task<ActionResult<IReadOnlyList<ShiftOfferDto>>> Mine(string companyId)
        {
            var actor = await _acting.ResolveAsync(User, companyId);
            if (actor.PersonId is not { } me) return Ok(Array.Empty<ShiftOfferDto>());
            return Ok(await _offers.OpenForAsync(companyId, me));
        }

        [HttpPost("{offerId}/accept")]
        [Authorize(Policy = PermissionSeedService.AnswerShiftOffers)]
        public async Task<IActionResult> Accept(string companyId, int offerId, [FromBody] AnswerShiftOfferDto answer)
        {
            var actor = await _acting.ResolveAsync(User, companyId);
            if (actor.PersonId is not { } me) return NotFound();
            return Answered(await _offers.AcceptAsync(companyId, offerId, answer.Version, me, actor));
        }

        [HttpPost("{offerId}/decline")]
        [Authorize(Policy = PermissionSeedService.AnswerShiftOffers)]
        public async Task<IActionResult> Decline(string companyId, int offerId)
        {
            var actor = await _acting.ResolveAsync(User, companyId);
            if (actor.PersonId is not { } me) return NotFound();
            return Answered(await _offers.DeclineAsync(companyId, offerId, me));
        }

        private IActionResult Answered(ShiftOfferOutcome outcome) => outcome.StatusCode switch
        {
            200 => Ok(new { status = outcome.Status }),
            404 => NotFound(),
            _ => StatusCode(outcome.StatusCode, new { code = outcome.Code }),
        };
    }
}
