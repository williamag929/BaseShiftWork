using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    /// <summary>
    /// Anonymous photo upload for kiosk devices (same trust model as the kiosk clock endpoint).
    /// Accepts small JPEG/PNG files only, for a company that exists.
    /// </summary>
    [ApiController]
    [Route("api/kiosk/{companyId}/photo")]
    public class KioskPhotosController : ControllerBase
    {
        public const long MaxBytes = 5 * 1024 * 1024;

        private readonly ShiftWorkContext _context;
        private readonly IAwsS3Service _s3;
        private readonly IConfiguration _configuration;
        private readonly ILogger<KioskPhotosController> _logger;

        public KioskPhotosController(
            ShiftWorkContext context,
            IAwsS3Service s3,
            IConfiguration configuration,
            ILogger<KioskPhotosController> logger)
        {
            _context = context;
            _s3 = s3;
            _configuration = configuration;
            _logger = logger;
        }

        [HttpPost]
        [AllowAnonymous]
        [RequireKioskKey]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> Upload(string companyId, IFormFile? file)
        {
            var problem = await PhotoFile.PunchPhotoProblemAsync(file, MaxBytes);
            if (problem != null) return BadRequest(new { message = problem });

            if (string.IsNullOrWhiteSpace(companyId) ||
                !await _context.Companies.AnyAsync(c => c.CompanyId == companyId))
                return NotFound(new { message = "Company not found." });

            var response = await _s3.UploadFileAsync(PhotoFile.Bucket(_configuration), file!);
            if (response.StatusCode < 200 || response.StatusCode >= 300)
            {
                _logger.LogError("Kiosk photo upload failed for company {CompanyId}: {Status} {Message}",
                    companyId, response.StatusCode, response.Message);
                return StatusCode(502, new { message = "Could not store the photo." });
            }

            return Ok(new { url = response.Message });
        }
    }
}
