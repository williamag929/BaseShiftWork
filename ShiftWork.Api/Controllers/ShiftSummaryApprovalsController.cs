using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}/[controller]")]
    public class ShiftSummaryApprovalsController : ControllerBase
    {
        private readonly ShiftWorkContext _context;
        private readonly IActingPersonService _actingPerson;

        public ShiftSummaryApprovalsController(ShiftWorkContext context, IActingPersonService actingPerson)
        {
            _context = context;
            _actingPerson = actingPerson;
        }

        [HttpPut]
        [Authorize(Policy = "shift-summary-approvals.update")]
        public async Task<IActionResult> Upsert(int companyId, [FromBody] UpdateShiftSummaryApprovalRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Status))
                return BadRequest("Invalid request");

            var companyKey = companyId.ToString();
            var actor = await _actingPerson.ResolveAsync(User, companyKey);
            if (!actor.IsKnown) return StatusCode(403, "Your account is not linked to this company.");

            var existing = await _context.ShiftSummaryApprovals.FirstOrDefaultAsync(a =>
                a.CompanyId == companyKey && a.PersonId == request.PersonId && a.Day == request.Day.Date);

            if (existing == null)
            {
                existing = new ShiftSummaryApproval
                {
                    CompanyId = companyKey,
                    PersonId = request.PersonId,
                    Day = request.Day.Date,
                };
                _context.ShiftSummaryApprovals.Add(existing);
            }

            existing.Status = request.Status;
            existing.ApprovedBy = actor.PersonId;
            existing.ApprovedByCompanyUserId = actor.CompanyUserId;
            existing.ApprovedAt = request.Status == "approved" ? DateTime.UtcNow : null;
            existing.Notes = request.Notes;

            await _context.SaveChangesAsync();
            return Ok(new { message = "Saved", existing.PersonId, existing.Day, existing.Status });
        }
    }
}
