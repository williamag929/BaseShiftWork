using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IProcoreService
    {
        Task<ProcoreConnection?> GetConnectionAsync(string companyId);
        Task<ProcoreConnection> SaveConnectionAsync(string companyId, ProcoreConnectionInputDto input);
        Task<ProcoreSyncResultDto> TestConnectionAsync(string companyId);
        bool NeedsReconnect(ProcoreConnection connection);
        bool ServerKeyMissing { get; }
        Task<ProcoreSyncResultDto> PushDailyReportManpowerAsync(string companyId, Guid reportId);
        Task<ProcoreSyncResultDto> PushDailyReportTimesheetsAsync(string companyId, Guid reportId);
    }

    /// <summary>
    /// Integrates ShiftWork with Procore. Pushes aggregate daily-log manpower (workers + hours)
    /// to Procore projects. Uses OAuth 2.0 client-credentials with a cached access token.
    /// </summary>
    public class ProcoreService : IProcoreService
    {
        private readonly ShiftWorkContext _context;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IWorkedTimeService _workedTime;
        private readonly ILogger<ProcoreService> _logger;
        private readonly ProcoreSecrets _secrets;
        private readonly ProcoreHosts _hosts;

        // Refresh a little before the token actually expires to avoid edge-of-expiry 401s.
        private static readonly TimeSpan TokenExpiryBuffer = TimeSpan.FromMinutes(2);

        public ProcoreService(ShiftWorkContext context, IHttpClientFactory httpClientFactory, IWorkedTimeService workedTime, ILogger<ProcoreService> logger, ProcoreSecrets secrets, ProcoreHosts hosts)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
            _workedTime = workedTime ?? throw new ArgumentNullException(nameof(workedTime));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
            _hosts = hosts ?? throw new ArgumentNullException(nameof(hosts));
        }

        private void CheckAddresses(string baseUrl, string tokenUrl)
        {
            if (!_hosts.Allows(baseUrl) || !_hosts.Allows(tokenUrl))
                throw new ProcoreException("address_refused", "Use an https Procore address in the API base URL and the token URL.");
        }

        public async Task<ProcoreConnection?> GetConnectionAsync(string companyId)
        {
            return await _context.ProcoreConnections
                .FirstOrDefaultAsync(c => c.CompanyId == companyId);
        }

        public async Task<ProcoreConnection> SaveConnectionAsync(string companyId, ProcoreConnectionInputDto input)
        {
            // Before anything changes: a new secret is never saved as typed.
            if (!string.IsNullOrWhiteSpace(input.ClientSecret) && !_secrets.HasKey) throw new SecretsKeyMissingException();

            var connection = await GetConnectionAsync(companyId);
            var current = connection ?? new ProcoreConnection();
            var baseUrl = !string.IsNullOrWhiteSpace(input.BaseUrl) ? input.BaseUrl.TrimEnd('/') : current.BaseUrl;
            var tokenUrl = !string.IsNullOrWhiteSpace(input.TokenUrl) ? input.TokenUrl : current.TokenUrl;
            CheckAddresses(baseUrl, tokenUrl);

            // Whoever changes where the saved secret goes has to know it.
            if (string.IsNullOrWhiteSpace(input.ClientSecret) && !string.IsNullOrEmpty(current.ClientSecret)
                && ((input.ClientId ?? string.Empty) != (current.ClientId ?? string.Empty)
                    || baseUrl.TrimEnd('/') != current.BaseUrl.TrimEnd('/')
                    || tokenUrl.TrimEnd('/') != current.TokenUrl.TrimEnd('/')))
            {
                throw new ProcoreException("secret_needed", "Enter the client secret again to change the client id or the addresses.");
            }

            if (connection == null)
            {
                connection = new ProcoreConnection { CompanyId = companyId, CreatedAt = DateTime.UtcNow };
                _context.ProcoreConnections.Add(connection);
            }

            connection.ProcoreCompanyId = input.ProcoreCompanyId;
            connection.ClientId = input.ClientId;

            // Only overwrite the secret when a new value is supplied.
            if (!string.IsNullOrWhiteSpace(input.ClientSecret))
            {
                connection.ClientSecret = _secrets.Seal(connection.CompanyId, ProcoreSecrets.ClientSecret, input.ClientSecret);
            }

            connection.BaseUrl = baseUrl;
            connection.TokenUrl = tokenUrl;
            connection.Enabled = input.Enabled;
            connection.AutoPushOnSubmit = input.AutoPushOnSubmit;
            connection.TimesheetSyncEnabled = input.TimesheetSyncEnabled;
            connection.UpdatedAt = DateTime.UtcNow;

            // Credentials changed — invalidate any cached token.
            connection.AccessToken = null;
            connection.TokenExpiresAt = null;
            // Written even if it was empty when read: a token may have been stored since.
            var entry = _context.Entry(connection);
            if (entry.State != EntityState.Added)
            {
                entry.Property(c => c.AccessToken).IsModified = true;
                entry.Property(c => c.TokenExpiresAt).IsModified = true;
            }

            await _context.SaveChangesAsync();
            return connection;
        }

        public bool ServerKeyMissing => !_secrets.HasKey;

        public bool NeedsReconnect(ProcoreConnection connection) =>
            _secrets.HasKey && !string.IsNullOrEmpty(connection.ClientSecret) &&
            _secrets.Open(connection.CompanyId, ProcoreSecrets.ClientSecret, connection.ClientSecret) == null;

        public async Task<ProcoreSyncResultDto> TestConnectionAsync(string companyId)
        {
            var connection = await GetConnectionAsync(companyId);
            if (connection == null)
            {
                return Fail("No Procore connection configured for this company.", "no_connection");
            }

            try
            {
                var token = await GetAccessTokenAsync(connection);
                if (string.IsNullOrEmpty(token))
                {
                    return Fail("Could not obtain an access token. Check the client id/secret and token URL.", "token_refused");
                }

                return new ProcoreSyncResultDto
                {
                    Success = true,
                    Status = "Pushed",
                    Message = "Successfully authenticated with Procore."
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Procore test connection failed for company {CompanyId}.", companyId);
                var code = ex switch
                {
                    ProcoreException refusal => refusal.Code,
                    SecretsKeyMissingException => "secrets_key_missing",
                    _ => null,
                };
                return Fail($"Connection test failed: {ex.Message}", code);
            }
        }

        public async Task<ProcoreSyncResultDto> PushDailyReportManpowerAsync(string companyId, Guid reportId)
        {
            var connection = await GetConnectionAsync(companyId);
            if (connection == null || !connection.Enabled)
            {
                return Skip("Procore integration is not enabled for this company.");
            }

            var report = await _context.LocationDailyReports
                .Include(r => r.Location)
                .FirstOrDefaultAsync(r => r.ReportId == reportId && r.CompanyId == companyId);

            if (report == null)
            {
                return Fail("Daily report not found.");
            }
            if (report.Status != "Approved")
            {
                return Skip("Approve the report first.");
            }

            var projectId = report.Location?.ExternalCode;
            if (string.IsNullOrWhiteSpace(projectId))
            {
                return Skip($"Location '{report.Location?.Name}' has no Procore project id (ExternalCode). Map it before syncing.");
            }

            try
            {
                // Group worked hours by the cost code of each shift's area. A location with no
                // area cost codes yields a single unassigned bucket — i.e. one aggregate row, as before.
                var buckets = await GetPerCostCodeHoursAsync(companyId, report.LocationId, report.ReportDate);
                if (buckets.Count == 0)
                {
                    return await RecordResult(connection, Skip("No clocked hours to push for this report."));
                }

                var token = await GetAccessTokenAsync(connection);
                if (string.IsNullOrEmpty(token))
                {
                    return await RecordResult(connection, Fail("Could not authenticate with Procore."));
                }

                // Resolve ShiftWork cost codes to their Procore ids (ExternalCode).
                var costCodeIds = buckets.Where(b => b.CostCodeId.HasValue).Select(b => b.CostCodeId!.Value).ToList();
                var costCodeExternal = await _context.CostCodes
                    .Where(c => c.CompanyId == companyId && costCodeIds.Contains(c.CostCodeId))
                    .ToDictionaryAsync(c => c.CostCodeId, c => c.ExternalCode);

                var url = $"{connection.BaseUrl}/rest/v1.0/projects/{projectId}/manpower_logs";
                var logDate = report.ReportDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var client = _httpClientFactory.CreateClient("procore");

                int pushedRows = 0, totalWorkers = 0;
                decimal totalHours = 0m;
                var failures = new List<string>();

                foreach (var (costCodeId, workers, hours) in buckets)
                {
                    string? procoreCostCode = null;
                    if (costCodeId.HasValue) costCodeExternal.TryGetValue(costCodeId.Value, out procoreCostCode);

                    // Procore manpower_log shape is best-guess; verify against a real tenant.
                    object manpower = string.IsNullOrWhiteSpace(procoreCostCode)
                        ? new { log_date = logDate, num_workers = workers, hours, notes = "Pushed from Loqzen" }
                        : new { log_date = logDate, num_workers = workers, hours, cost_code_id = procoreCostCode, notes = "Pushed from Loqzen" };

                    using var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new { manpower_log = manpower }), Encoding.UTF8, "application/json")
                    };
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    if (!string.IsNullOrWhiteSpace(connection.ProcoreCompanyId))
                    {
                        request.Headers.Add("Procore-Company-Id", connection.ProcoreCompanyId);
                    }

                    var response = await client.SendAsync(request);
                    if (response.IsSuccessStatusCode)
                    {
                        pushedRows++;
                        totalWorkers += workers;
                        totalHours += hours;
                    }
                    else
                    {
                        var body = await response.Content.ReadAsStringAsync();
                        var label = procoreCostCode ?? (costCodeId?.ToString() ?? "unassigned");
                        failures.Add($"{label}: {(int)response.StatusCode}");
                        _logger.LogWarning(
                            "Procore manpower push failed for project {ProjectId} cost code {Label} ({Status}): {Body}",
                            projectId, label, (int)response.StatusCode, body);
                    }
                }

                var success = failures.Count == 0;
                var message = success
                    ? $"Pushed {pushedRows} manpower row(s) grouped by cost code ({totalWorkers} workers, {totalHours} hours)."
                    : $"Pushed {pushedRows} row(s); {failures.Count} failed — {string.Join("; ", failures)}";

                _logger.LogInformation(
                    "Procore manpower push for project {ProjectId} ({Date}): {Rows} rows, {Workers} workers, {Hours} hours.",
                    projectId, report.ReportDate, pushedRows, totalWorkers, totalHours);

                return await RecordResult(connection, new ProcoreSyncResultDto
                {
                    Success = success,
                    Status = success ? "Pushed" : "Failed",
                    Message = message,
                    ProcoreProjectId = projectId,
                    Workers = totalWorkers,
                    Hours = totalHours
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error pushing manpower to Procore for report {ReportId} (company {CompanyId}).", reportId, companyId);
                return await RecordResult(connection, Fail($"Push failed: {ex.Message}"));
            }
        }

        public async Task<ProcoreSyncResultDto> PushDailyReportTimesheetsAsync(string companyId, Guid reportId)
        {
            var connection = await GetConnectionAsync(companyId);
            if (connection == null || !connection.Enabled)
            {
                return Skip("Procore integration is not enabled for this company.");
            }
            if (!connection.TimesheetSyncEnabled)
            {
                return Skip("Timesheet sync is disabled for this company.");
            }

            var report = await _context.LocationDailyReports
                .Include(r => r.Location)
                .FirstOrDefaultAsync(r => r.ReportId == reportId && r.CompanyId == companyId);

            if (report == null)
            {
                return Fail("Daily report not found.");
            }
            if (report.Status != "Approved")
            {
                return Skip("Approve the report first.");
            }

            var projectId = report.Location?.ExternalCode;
            if (string.IsNullOrWhiteSpace(projectId))
            {
                return Skip($"Location '{report.Location?.Name}' has no Procore project id (ExternalCode). Map it before syncing.");
            }

            try
            {
                var perPerson = await GetPerPersonHoursAsync(companyId, report.LocationId, report.ReportDate);
                if (perPerson.Count == 0)
                {
                    return await RecordResult(connection, Skip("No clocked hours to push for this report."));
                }

                var token = await GetAccessTokenAsync(connection);
                if (string.IsNullOrEmpty(token))
                {
                    return await RecordResult(connection, Fail("Could not authenticate with Procore."));
                }

                // Map ShiftWork people to their Procore party id via Person.ExternalCode.
                var personIds = perPerson.Keys.ToList();
                var people = await _context.Persons
                    .Where(p => p.CompanyId == companyId && personIds.Contains(p.PersonId))
                    .ToDictionaryAsync(p => p.PersonId, p => p);

                var client = _httpClientFactory.CreateClient("procore");
                var url = $"{connection.BaseUrl}/rest/v1.0/projects/{projectId}/timecard_entries";
                var date = report.ReportDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                int pushed = 0, skipped = 0;
                var failures = new List<string>();

                foreach (var (personId, hours) in perPerson)
                {
                    people.TryGetValue(personId, out var person);
                    var partyId = person?.ExternalCode;
                    if (string.IsNullOrWhiteSpace(partyId))
                    {
                        // Unmapped worker — cannot attribute the timecard entry in Procore.
                        skipped++;
                        continue;
                    }

                    // Procore timecard entry shape is best-guess; verify against a real tenant.
                    var payload = new
                    {
                        timecard_entry = new
                        {
                            date,
                            hours = Math.Round(hours, 2),
                            party_id = partyId
                        }
                    };

                    using var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                    };
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    if (!string.IsNullOrWhiteSpace(connection.ProcoreCompanyId))
                    {
                        request.Headers.Add("Procore-Company-Id", connection.ProcoreCompanyId);
                    }

                    var response = await client.SendAsync(request);
                    if (response.IsSuccessStatusCode)
                    {
                        pushed++;
                    }
                    else
                    {
                        var body = await response.Content.ReadAsStringAsync();
                        failures.Add($"{person?.Name ?? personId.ToString()}: {(int)response.StatusCode}");
                        _logger.LogWarning(
                            "Procore timecard push failed for person {PersonId} on project {ProjectId} ({Status}): {Body}",
                            personId, projectId, (int)response.StatusCode, body);
                    }
                }

                var success = failures.Count == 0;
                var message = $"Timecards: {pushed} pushed, {skipped} skipped (unmapped worker)"
                            + (failures.Count > 0 ? $", {failures.Count} failed — {string.Join("; ", failures)}" : ".");

                return await RecordResult(connection, new ProcoreSyncResultDto
                {
                    Success = success,
                    Status = success ? "Pushed" : "Failed",
                    Message = message,
                    ProcoreProjectId = projectId,
                    Workers = pushed
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error pushing timesheets to Procore for report {ReportId} (company {CompanyId}).", reportId, companyId);
                return await RecordResult(connection, Fail($"Timesheet push failed: {ex.Message}"));
            }
        }

        private async Task<List<AttributedShift>> GetFinishedShiftsAsync(string companyId, int locationId, DateOnly date) =>
            (await _workedTime.GetAsync(companyId, date, date, locationId: locationId))
                .Where(s => s.Shift.State == WorkedShiftState.Complete)
                .ToList();

        private static decimal Hours(IEnumerable<AttributedShift> shifts) => Math.Round(shifts.Sum(s => s.Shift.WorkedMinutes) / 60m, 2);

        private async Task<Dictionary<int, decimal>> GetPerPersonHoursAsync(string companyId, int locationId, DateOnly date) =>
            (await GetFinishedShiftsAsync(companyId, locationId, date))
                .GroupBy(s => s.Shift.PersonId)
                .Select(g => (PersonId: g.Key, Hours: Hours(g)))
                .Where(p => p.Hours > 0)
                .ToDictionary(p => p.PersonId, p => p.Hours);

        /// <summary>
        /// Groups each shift by the cost code of its area, so a person who worked two cost codes counts in both.
        /// Shifts with no area, or an area with no cost code, go to the null (unassigned) bucket.
        /// </summary>
        private async Task<List<(int? CostCodeId, int Workers, decimal Hours)>> GetPerCostCodeHoursAsync(string companyId, int locationId, DateOnly date)
        {
            var shifts = await GetFinishedShiftsAsync(companyId, locationId, date);
            var areaIds = shifts.Where(s => s.AreaId.HasValue).Select(s => s.AreaId!.Value).Distinct().ToList();
            var costCodes = await _context.Areas
                .Where(a => a.CompanyId == companyId && areaIds.Contains(a.AreaId))
                .ToDictionaryAsync(a => a.AreaId, a => a.CostCodeId);

            return shifts
                .GroupBy(s => s.AreaId.HasValue ? costCodes.GetValueOrDefault(s.AreaId.Value) : null)
                .Select(g => (g.Key, g.Select(s => s.Shift.PersonId).Distinct().Count(), Hours(g)))
                .Where(b => b.Item3 > 0)
                .ToList();
        }

        /// <summary>
        /// Returns a valid access token, refreshing via the client-credentials grant if the cache is empty/expired.
        /// </summary>
        private async Task<string?> GetAccessTokenAsync(ProcoreConnection connection)
        {
            CheckAddresses(connection.BaseUrl, connection.TokenUrl);

            var cached = _secrets.Open(connection.CompanyId, ProcoreSecrets.AccessToken, connection.AccessToken);
            if (cached != null
                && connection.TokenExpiresAt.HasValue
                && connection.TokenExpiresAt.Value - TokenExpiryBuffer > DateTime.UtcNow)
            {
                return cached;
            }

            if (string.IsNullOrWhiteSpace(connection.ClientId) || string.IsNullOrWhiteSpace(connection.ClientSecret))
            {
                throw new ProcoreException("not_configured", "Procore client id/secret are not configured.");
            }

            if (!_secrets.HasKey && ProcoreSecrets.IsSealed(connection.ClientSecret)) throw new SecretsKeyMissingException();
            var secret = _secrets.Open(connection.CompanyId, ProcoreSecrets.ClientSecret, connection.ClientSecret)
                ?? throw new ProcoreException("secret_unreadable", "Procore has to be connected again: the saved client secret can't be opened. Enter it again.");

            var client = _httpClientFactory.CreateClient("procore");
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = connection.ClientId!,
                ["client_secret"] = secret
            });

            var response = await client.PostAsync(connection.TokenUrl, form);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                // The answer is not repeated: it can echo what was sent.
                throw new ProcoreException("token_refused", $"Token endpoint returned {(int)response.StatusCode}.");
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var accessToken = root.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            var expiresIn = root.TryGetProperty("expires_in", out var ei) && ei.TryGetInt32(out var s) ? s : 3600;

            // Without a key the token is used once and not kept.
            var kept = accessToken != null && _secrets.HasKey
                ? _secrets.Seal(connection.CompanyId, ProcoreSecrets.AccessToken, accessToken)
                : null;
            await KeepTokenAsync(connection, kept, DateTime.UtcNow.AddSeconds(expiresIn));

            return accessToken;
        }

        /// <summary>Only while the credentials it was asked with are still the saved ones.</summary>
        private async Task KeepTokenAsync(ProcoreConnection asked, string? token, DateTime expiresAt)
        {
            var (id, clientId, secret, tokenUrl) = (asked.ProcoreConnectionId, asked.ClientId, asked.ClientSecret, asked.TokenUrl);
            var same = _context.ProcoreConnections.Where(c =>
                c.ProcoreConnectionId == id && c.ClientId == clientId && c.ClientSecret == secret && c.TokenUrl == tokenUrl);
            if (_context.Database.IsRelational())
            {
                await same.ExecuteUpdateAsync(set => set
                    .SetProperty(c => c.AccessToken, token)
                    .SetProperty(c => c.TokenExpiresAt, expiresAt));
            }
            else if (await same.AsNoTracking().AnyAsync())
            {
                // The in-memory database of the tests has no conditional update.
                asked.AccessToken = token;
                asked.TokenExpiresAt = expiresAt;
                await _context.SaveChangesAsync();
            }
        }

        private async Task<ProcoreSyncResultDto> RecordResult(ProcoreConnection connection, ProcoreSyncResultDto result)
        {
            connection.LastSyncAt = DateTime.UtcNow;
            connection.LastSyncStatus = result.Status;
            connection.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return result;
        }

        private static ProcoreSyncResultDto Fail(string message, string? code = null) =>
            new() { Success = false, Status = "Failed", Message = message, Code = code };

        private static ProcoreSyncResultDto Skip(string message) =>
            new() { Success = false, Status = "Skipped", Message = message };
    }
}
