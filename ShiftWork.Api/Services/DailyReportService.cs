using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public record ReportDecision(LocationDailyReport? Report, int StatusCode, string? Error)
    {
        public static ReportDecision Ok(LocationDailyReport report) => new(report, 200, null);
        public static ReportDecision Refused(int statusCode, string error) => new(null, statusCode, error);
    }

    public interface IDailyReportService
    {
        Task<List<LocationDailyReport>> GetReportsAsync(string companyId, int locationId, DateOnly? startDate = null, DateOnly? endDate = null, string? status = null);
        Task<LocationDailyReport> GetOrCreateAsync(string companyId, int locationId, DateOnly date);
        Task<ReportDecision> UpdateAsync(Guid reportId, string companyId, string? notes, string status, int submittedByPersonId);
        Task<ReportDecision> ApproveAsync(Guid reportId, string companyId, ActingPerson actor);
        Task<ReportMedia?> AddMediaAsync(Guid reportId, string companyId, int personId, string mediaType, string mediaUrl, string? caption, Guid? shiftEventId = null);
        Task<bool> RemoveMediaAsync(Guid mediaId, Guid reportId, string companyId);
    }

    public class DailyReportService : IDailyReportService
    {
        private readonly ShiftWorkContext _context;
        private readonly IWeatherService _weather;
        private readonly IProcoreService _procore;
        private readonly IWorkedTimeService _workedTime;
        private readonly ILogger<DailyReportService> _logger;

        public DailyReportService(ShiftWorkContext context, IWeatherService weather, IProcoreService procore, IWorkedTimeService workedTime, ILogger<DailyReportService> logger)
        {
            _context = context;
            _weather = weather;
            _procore = procore;
            _workedTime = workedTime;
            _logger = logger;
        }

        public async Task<List<LocationDailyReport>> GetReportsAsync(string companyId, int locationId, DateOnly? startDate = null, DateOnly? endDate = null, string? status = null)
        {
            var query = _context.LocationDailyReports
                .Include(r => r.Media)
                .Where(r => r.CompanyId == companyId && r.LocationId == locationId);

            if (startDate.HasValue) query = query.Where(r => r.ReportDate >= startDate.Value);
            if (endDate.HasValue)   query = query.Where(r => r.ReportDate <= endDate.Value);
            if (!string.IsNullOrEmpty(status)) query = query.Where(r => r.Status == status);

            return await query.OrderByDescending(r => r.ReportDate).ToListAsync();
        }

        public async Task<LocationDailyReport> GetOrCreateAsync(string companyId, int locationId, DateOnly date)
        {
            var report = await _context.LocationDailyReports
                .Include(r => r.Media)
                .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.LocationId == locationId && r.ReportDate == date);

            if (report != null)
            {
                await RefreshDraftTotalsAsync(report);
                return report;
            }

            // Auto-create draft for the requested date
            report = new LocationDailyReport
            {
                CompanyId = companyId,
                LocationId = locationId,
                ReportDate = date,
                Status = "Draft",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            // Fetch weather for today only — historical dates skip it
            if (date == DateOnly.FromDateTime(DateTime.UtcNow))
            {
                var location = await _context.Locations.FindAsync(locationId);
                if (location != null && !string.IsNullOrEmpty(location.GeoCoordinates))
                {
                    var coords = ParseCoordinates(location.GeoCoordinates);
                    if (coords.HasValue)
                    {
                        var snapshot = await _weather.GetCurrentWeatherAsync(coords.Value.lat, coords.Value.lon);
                        if (snapshot != null)
                            report.WeatherDataJson = JsonSerializer.Serialize(snapshot);
                    }
                }
            }

            var (employees, hours) = await AggregateShiftTotalsAsync(companyId, locationId, date);
            report.TotalEmployees = employees;
            report.TotalHours = hours;

            _context.LocationDailyReports.Add(report);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Daily report created for Location {LocationId} on {Date} at Company {CompanyId}", locationId, date, companyId);
            return report;
        }

        public async Task<ReportDecision> UpdateAsync(Guid reportId, string companyId, string? notes, string status, int submittedByPersonId)
        {
            if (status == "Approved") return ReportDecision.Refused(400, "Use approve.");
            if (status is not ("Draft" or "Submitted")) return ReportDecision.Refused(400, "Unknown status.");

            var report = await FindAsync(reportId, companyId);
            if (report == null) return ReportDecision.Refused(404, "Daily report not found.");
            if (report.Status == "Approved") return ReportDecision.Refused(409, "This report is already approved.");

            report.Notes = notes;
            report.UpdatedAt = DateTime.UtcNow;
            if (status == "Submitted" && report.Status == "Draft")
            {
                await SnapshotTotalsAsync(report);
                report.SubmittedByPersonId = submittedByPersonId;
            }
            report.Status = status;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return ReportDecision.Refused(409, "Someone else changed this report. Open it again.");
            }

            _logger.LogInformation("Report {ReportId} status changed to {Status} by Person {PersonId} at Company {CompanyId}", reportId, status, submittedByPersonId, companyId);
            return ReportDecision.Ok(report);
        }

        public async Task<ReportDecision> ApproveAsync(Guid reportId, string companyId, ActingPerson actor)
        {
            var report = await FindAsync(reportId, companyId);
            if (report == null) return ReportDecision.Refused(404, "Daily report not found.");
            if (report.Status == "Approved") return ReportDecision.Refused(409, "This report is already approved.");
            if (report.Status != "Submitted") return ReportDecision.Refused(409, "Submit the report first.");

            await SnapshotTotalsAsync(report);
            report.Status = "Approved";
            report.UpdatedAt = DateTime.UtcNow;
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // Two approvals at once: only the one that saved may send to Procore.
                return ReportDecision.Refused(409, "This report is already approved.");
            }

            _logger.LogInformation("Report {ReportId} approved by Person {PersonId} / CompanyUser {CompanyUserId} at Company {CompanyId}", reportId, actor.PersonId, actor.CompanyUserId, companyId);
            await PushToProcoreAsync(companyId, reportId);
            return ReportDecision.Ok(report);
        }

        private Task<LocationDailyReport?> FindAsync(Guid reportId, string companyId) =>
            _context.LocationDailyReports
                .Include(r => r.Media)
                .FirstOrDefaultAsync(r => r.ReportId == reportId && r.CompanyId == companyId);

        private async Task SnapshotTotalsAsync(LocationDailyReport report)
        {
            (report.TotalEmployees, report.TotalHours) = await AggregateShiftTotalsAsync(report.CompanyId, report.LocationId, report.ReportDate);
        }

        // Never undoes an approval: a report that Procore rejected can be sent again from the Procore page.
        private async Task PushToProcoreAsync(string companyId, Guid reportId)
        {
            try
            {
                var connection = await _procore.GetConnectionAsync(companyId);
                if (connection is not { Enabled: true, AutoPushOnSubmit: true }) return;

                var result = await _procore.PushDailyReportManpowerAsync(companyId, reportId);
                _logger.LogInformation("Procore manpower auto-push for report {ReportId}: {Status} — {Message}", reportId, result.Status, result.Message);

                if (connection.TimesheetSyncEnabled)
                {
                    var tsResult = await _procore.PushDailyReportTimesheetsAsync(companyId, reportId);
                    _logger.LogInformation("Procore timesheet auto-push for report {ReportId}: {Status} — {Message}", reportId, tsResult.Status, tsResult.Message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Procore auto-push failed for report {ReportId} (company {CompanyId}).", reportId, companyId);
            }
        }

        public async Task<ReportMedia?> AddMediaAsync(Guid reportId, string companyId, int personId, string mediaType, string mediaUrl, string? caption, Guid? shiftEventId = null)
        {
            var belongsToCompany = await _context.LocationDailyReports
                .AnyAsync(r => r.ReportId == reportId && r.CompanyId == companyId);

            if (!belongsToCompany) return null;

            var media = new ReportMedia
            {
                ReportId = reportId,
                PersonId = personId,
                MediaType = mediaType,
                MediaUrl = mediaUrl,
                Caption = caption,
                ShiftEventId = shiftEventId,
                UploadedAt = DateTime.UtcNow
            };

            _context.ReportMedia.Add(media);
            await _context.SaveChangesAsync();
            return media;
        }

        public async Task<bool> RemoveMediaAsync(Guid mediaId, Guid reportId, string companyId)
        {
            var belongsToCompany = await _context.LocationDailyReports
                .AnyAsync(r => r.ReportId == reportId && r.CompanyId == companyId);

            if (!belongsToCompany) return false;

            var media = await _context.ReportMedia
                .FirstOrDefaultAsync(m => m.MediaId == mediaId && m.ReportId == reportId);

            if (media == null) return false;

            _context.ReportMedia.Remove(media);
            await _context.SaveChangesAsync();
            return true;
        }

        // A draft follows the punches during the day; the totals stop moving once it is submitted.
        private async Task RefreshDraftTotalsAsync(LocationDailyReport report)
        {
            if (report.Status != "Draft") return;
            var (employees, hours) = await AggregateShiftTotalsAsync(report.CompanyId, report.LocationId, report.ReportDate);
            if (report.TotalEmployees == employees && report.TotalHours == hours) return;

            report.TotalEmployees = employees;
            report.TotalHours = hours;
            await _context.SaveChangesAsync();
        }

        private async Task<(int employees, decimal hours)> AggregateShiftTotalsAsync(string companyId, int locationId, DateOnly date)
        {
            var finished = (await _workedTime.GetAsync(companyId, date, date, locationId: locationId))
                .Where(s => s.Shift.State == WorkedShiftState.Complete)
                .ToList();
            return (finished.Select(s => s.Shift.PersonId).Distinct().Count(),
                Math.Round(finished.Sum(s => s.Shift.WorkedMinutes) / 60m, 2));
        }

        private static (double lat, double lon)? ParseCoordinates(string geoCoordinates)
        {
            // Supports "lat,lon" string format
            var parts = geoCoordinates.Split(',');
            if (parts.Length == 2
                && double.TryParse(parts[0].Trim(), out var lat)
                && double.TryParse(parts[1].Trim(), out var lon))
                return (lat, lon);

            return null;
        }
    }
}
