using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    [ApiController]
    [Route("api/companies/{companyId}/locations/{locationId:int}/daily-reports")]
    [Authorize]
    public class DailyReportsController : ControllerBase
    {
        private readonly IDailyReportService _reports;
        private readonly IActingPersonService _actingPerson;
        private readonly IReportPhotoStore _photos;
        private readonly ILogger<DailyReportsController> _logger;

        public DailyReportsController(IDailyReportService reports, IActingPersonService actingPerson, IReportPhotoStore photos, ILogger<DailyReportsController> logger)
        {
            _reports = reports;
            _actingPerson = actingPerson;
            _photos = photos;
            _logger = logger;
        }

        [HttpGet]
        [Authorize(Policy = "reports.read")]
        public async Task<ActionResult<PagedResultDto<DailyReportDto>>> GetReports(
            string companyId,
            int locationId,
            [FromQuery] string? startDate = null,
            [FromQuery] string? endDate = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 25)
        {
            try
            {
                pageSize = Math.Clamp(pageSize, 1, 100);
                var start = ParseDate(startDate);
                var end   = ParseDate(endDate);
                var reports = await _reports.GetReportsAsync(companyId, locationId, start, end, status);
                var totalCount = reports.Count;
                var paged = reports.Skip((page - 1) * pageSize).Take(pageSize);

                return Ok(new PagedResultDto<DailyReportDto>
                {
                    Items = paged.Select(ToDto),
                    TotalCount = totalCount,
                    Page = page,
                    PageSize = pageSize
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting reports for {CompanyId}/{LocationId}", companyId, locationId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpGet("{date}")]
        [Authorize(Policy = "reports.read")]
        public async Task<ActionResult<DailyReportDto>> GetReport(string companyId, int locationId, string date)
        {
            try
            {
                var reportDate = ParseDate(date);
                if (!reportDate.HasValue)
                    return BadRequest("Date must be in yyyy-MM-dd format.");

                var report = await _reports.GetOrCreateAsync(companyId, locationId, reportDate.Value);
                return Ok(ToDto(report));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting/creating report for {CompanyId}/{LocationId}/{Date}", companyId, locationId, date);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpPut("{reportId:guid}")]
        [Authorize(Policy = "reports.submit")]
        public async Task<ActionResult<DailyReportDto>> UpdateReport(
            string companyId,
            int locationId,
            Guid reportId,
            [FromBody] UpdateDailyReportDto dto)
        {
            try
            {
                var personId = await GetPersonIdAsync(companyId);
                return ToResult(await _reports.UpdateAsync(reportId, companyId, dto.Notes, dto.Status, personId));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating report {ReportId}", reportId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpPost("{reportId:guid}/approve")]
        [Authorize(Policy = "reports.approve")]
        public async Task<ActionResult<DailyReportDto>> ApproveReport(string companyId, int locationId, Guid reportId)
        {
            try
            {
                var actor = await _actingPerson.ResolveAsync(User, companyId);
                if (!actor.IsKnown) return StatusCode(403, new { message = "Your account is not linked to this company." });

                return ToResult(await _reports.ApproveAsync(reportId, companyId, actor));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error approving report {ReportId}", reportId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpPost("{reportId:guid}/media")]
        [Authorize(Policy = "reports.submit")]
        [RequestSizeLimit(ReportPhotoStore.MaxBytes + 1024 * 1024)]
        public async Task<ActionResult<ReportMediaDto>> AddMedia(
            string companyId,
            int locationId,
            Guid reportId,
            IFormFile? file,
            [FromForm] string mediaType,
            [FromForm] string? caption = null,
            [FromForm] Guid? shiftEventId = null)
        {
            var isNote = string.Equals(mediaType, "Note", StringComparison.OrdinalIgnoreCase);
            if (!isNote && !string.Equals(mediaType, "Photo", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Only photos and notes can be added." });
            if (isNote && string.IsNullOrWhiteSpace(caption))
                return BadRequest(new { message = "The note is empty." });

            try
            {
                if (!await _reports.ExistsAsync(reportId, companyId)) return NotFound();
                var personId = await GetPersonIdAsync(companyId);

                // A note is its caption: phones also send it as a text file, which is not kept.
                var stored = isNote ? new StoredPhoto("") : await _photos.SaveAsync(companyId, reportId, file);
                if (stored.Key == null) return StatusCode(stored.StatusCode, new { message = stored.Error });

                var media = await _reports.AddMediaAsync(reportId, companyId, personId, isNote ? "Note" : "Photo", stored.Key, caption, shiftEventId);
                if (media == null) return NotFound();
                return Ok(ToMediaDto(media));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding media to report {ReportId}", reportId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        [HttpDelete("{reportId:guid}/media/{mediaId:guid}")]
        [Authorize(Policy = "reports.submit")]
        public async Task<IActionResult> RemoveMedia(string companyId, int locationId, Guid reportId, Guid mediaId)
        {
            try
            {
                var removed = await _reports.RemoveMediaAsync(mediaId, reportId, companyId);
                if (removed == null) return NotFound();
                if (removed.MediaType != "Note") await _photos.DeleteAsync(removed.MediaUrl);
                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing media {MediaId} from report {ReportId}", mediaId, reportId);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        private ActionResult<DailyReportDto> ToResult(ReportDecision decision) =>
            decision.Report != null ? Ok(ToDto(decision.Report)) : StatusCode(decision.StatusCode, new { message = decision.Error });

        private async Task<int> GetPersonIdAsync(string companyId) =>
            (await _actingPerson.ResolveAsync(User, companyId)).PersonId ?? 0;

        private static DateOnly? ParseDate(string? dateStr)
        {
            if (string.IsNullOrEmpty(dateStr)) return null;
            return DateOnly.TryParseExact(dateStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        }

        private DailyReportDto ToDto(Models.LocationDailyReport r)
        {
            object? weatherData = null;
            if (!string.IsNullOrEmpty(r.WeatherDataJson))
            {
                try { weatherData = JsonSerializer.Deserialize<object>(r.WeatherDataJson); }
                catch { /* ignore malformed json */ }
            }

            return new DailyReportDto
            {
                ReportId = r.ReportId,
                CompanyId = r.CompanyId,
                LocationId = r.LocationId,
                ReportDate = r.ReportDate,
                WeatherData = weatherData,
                Notes = r.Notes,
                TotalEmployees = r.TotalEmployees,
                TotalHours = r.TotalHours,
                Status = r.Status,
                SubmittedByPersonId = r.SubmittedByPersonId,
                Media = r.Media?.Select(ToMediaDto).ToList() ?? new(),
                CreatedAt = r.CreatedAt,
                UpdatedAt = r.UpdatedAt
            };
        }

        private ReportMediaDto ToMediaDto(Models.ReportMedia m) => new()
        {
            MediaId = m.MediaId,
            MediaType = m.MediaType,
            MediaUrl = m.MediaType == "Note" ? "" : _photos.LinkFor(m.MediaUrl),
            Caption = m.Caption,
            PersonId = m.PersonId,
            PersonName = m.Person?.Name ?? "",
            UploadedAt = m.UploadedAt
        };
    }
}
