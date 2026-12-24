using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    /// <summary>The hours that go to the payroll system: what will be in the file, and the file.</summary>
    [ApiController]
    [Route("api/companies/{companyId}/payroll-export")]
    public class PayrollExportController : ControllerBase
    {
        private readonly IPayrollExportService _payroll;
        private readonly IActingPersonService _actingPerson;
        private readonly IAuthorizationService _authorization;
        private readonly ShiftWorkContext _context;

        public PayrollExportController(IPayrollExportService payroll, IActingPersonService actingPerson,
            IAuthorizationService authorization, ShiftWorkContext context)
        {
            _payroll = payroll;
            _actingPerson = actingPerson;
            _authorization = authorization;
            _context = context;
        }

        [HttpGet]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<IActionResult> Preview(string companyId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
            [FromQuery] string? shape, [FromQuery] int? locationId)
        {
            var (file, refused) = await BuildAsync(companyId, from, to, shape, locationId);
            return file == null ? BadRequest(new { message = refused }) : Ok(file);
        }

        [HttpGet("file")]
        [Authorize(Policy = "schedule-shift-summaries.read")]
        public async Task<IActionResult> Download(string companyId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
            [FromQuery] string? shape, [FromQuery] int? locationId, [FromQuery] string? fingerprint)
        {
            var (file, refused) = await BuildAsync(companyId, from, to, shape, locationId);
            if (file == null) return BadRequest(new { message = refused });
            if (file.Fingerprint != fingerprint)
                return Conflict(new { code = "payroll_changed", message = "The hours changed since they were shown." });
            return File(PayrollCsv.Write(file), "text/csv", file.FileName);
        }

        private async Task<(PayrollExportDto? File, string? Refused)> BuildAsync(
            string companyId, DateOnly? from, DateOnly? to, string? shape, int? locationId)
        {
            if (from is not { } first || to is not { } last) return (null, "Say the first and the last day.");
            PayrollShape? wanted = shape switch { null or "day" => PayrollShape.Day, "totals" => PayrollShape.Totals, _ => null };
            if (wanted is not { } kind) return (null, "The shape is day or totals.");

            // Other people's time off is shown to who decides it, here as in the time off list.
            var seesTimeOff = (await _authorization.AuthorizeAsync(User, "timeoff-requests.approve")).Succeeded;
            var own = (await _actingPerson.ResolveAsync(User, companyId)).PersonId;
            try
            {
                var file = await _payroll.BuildAsync(companyId,
                    new PayrollQuery(first, last, kind, locationId, HttpContext.SiteScope(), seesTimeOff, own));
                var company = await _context.Companies.Where(c => c.CompanyId == companyId).Select(c => c.Name).FirstOrDefaultAsync();
                file.FileName = PayrollCsv.FileName(company ?? "", first, last, kind);
                return (file, null);
            }
            catch (ArgumentException ex)
            {
                return (null, ex.Message);
            }
        }
    }
}
