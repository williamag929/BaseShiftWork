using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using Microsoft.EntityFrameworkCore;

namespace ShiftWork.Api.Services;

public class PushNotificationService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ShiftWorkContext _context;
    private readonly ILogger<PushNotificationService> _logger;
    private readonly INotificationService _notificationService;
    private readonly NotificationLocalizer _localizer;
    private static readonly string ExpoApiUrl = Environment.GetEnvironmentVariable("EXPO_PUSH_API_URL") is { Length: > 0 } url
        ? url : "https://exp.host/--/api/v2/push/send";
    private static readonly Regex ExpoTokenRegex = new(@"^(Expo|Exponent)PushToken\[.+\]$", RegexOptions.Compiled);
    private const int ExpoChunkSize = 100;

    public PushNotificationService(
        IHttpClientFactory httpClientFactory,
        ShiftWorkContext context,
        ILogger<PushNotificationService> logger,
        INotificationService notificationService,
        NotificationLocalizer localizer)
    {
        _httpClientFactory = httpClientFactory;
        _context = context;
        _logger = logger;
        _notificationService = notificationService;
        _localizer = localizer;
    }

    /// <summary>
    /// Send a localized push notification, resolving each recipient's language as
    /// Person.PreferredLanguage ?? CompanySettings.DefaultLanguage ?? "en" and sending
    /// one batch per language group. varsByLang supplies template variables per language
    /// (so dates can be formatted with the right culture).
    /// </summary>
    public async Task<bool> SendLocalizedNotificationAsync(
        string companyId,
        List<int> personIds,
        string templateKey,
        Func<string, Dictionary<string, string>>? varsByLang = null,
        Dictionary<string, object>? data = null)
    {
        var settings = await _context.CompanySettings.AsNoTracking()
            .Where(cs => cs.CompanyId == companyId)
            .Select(cs => new { cs.DefaultLanguage, cs.PushNotificationsEnabled })
            .FirstOrDefaultAsync();
        if (settings is { PushNotificationsEnabled: false }) return false;
        var companyDefault = NotificationLocalizer.Normalize(settings?.DefaultLanguage);

        var recipients = await _context.DeviceTokens
            .Where(dt => dt.CompanyId == companyId && personIds.Contains(dt.PersonId))
            .Join(_context.Persons,
                dt => dt.PersonId,
                p => p.PersonId,
                (dt, p) => new { dt.Token, p.PreferredLanguage })
            .ToListAsync();

        if (!recipients.Any())
        {
            _logger.LogWarning("No device tokens found for PersonIds {PersonIds}", string.Join(", ", personIds));
            return false;
        }

        var anySuccess = false;
        foreach (var group in recipients.GroupBy(r =>
            string.IsNullOrWhiteSpace(r.PreferredLanguage)
                ? companyDefault
                : NotificationLocalizer.Normalize(r.PreferredLanguage)))
        {
            var (title, body) = _localizer.Get(group.Key, templateKey, varsByLang?.Invoke(group.Key));
            anySuccess |= await SendNotificationsAsync(group.Select(r => r.Token).ToList(), title, body, data);
        }

        return anySuccess;
    }

    /// <summary>
    /// Localized send to every active employee in a company.
    /// </summary>
    public async Task<bool> SendLocalizedNotificationToCompanyAsync(
        string companyId,
        string templateKey,
        Func<string, Dictionary<string, string>>? varsByLang = null,
        Dictionary<string, object>? data = null)
    {
        var personIds = await _context.DeviceTokens
            .Where(dt => dt.CompanyId == companyId)
            .Select(dt => dt.PersonId)
            .Distinct()
            .ToListAsync();

        if (!personIds.Any())
        {
            _logger.LogWarning("No device tokens found for CompanyId {CompanyId}", companyId);
            return false;
        }

        return await SendLocalizedNotificationAsync(companyId, personIds, templateKey, varsByLang, data);
    }

    private static CultureInfo CultureFor(string lang) =>
        lang == "es" ? CultureInfo.GetCultureInfo("es") : CultureInfo.GetCultureInfo("en");

    /// <summary>
    /// Send push notification to a specific person
    /// </summary>
    public async Task<bool> SendNotificationToPersonAsync(
        string companyId,
        int personId,
        string title,
        string body,
        Dictionary<string, object>? data = null)
    {
        var tokens = await _context.DeviceTokens
            .Where(dt => dt.CompanyId == companyId && dt.PersonId == personId)
            .Select(dt => dt.Token)
            .ToListAsync();

        if (!tokens.Any())
        {
            _logger.LogWarning("No device tokens found for PersonId {PersonId}", personId);
            return false;
        }

        return await SendNotificationsAsync(tokens, title, body, data);
    }

    /// <summary>
    /// Send push notification to multiple people
    /// </summary>
    public async Task<bool> SendNotificationToMultiplePeopleAsync(
        string companyId,
        List<int> personIds,
        string title,
        string body,
        Dictionary<string, object>? data = null)
    {
        var tokens = await _context.DeviceTokens
            .Where(dt => dt.CompanyId == companyId && personIds.Contains(dt.PersonId))
            .Select(dt => dt.Token)
            .ToListAsync();

        if (!tokens.Any())
        {
            _logger.LogWarning("No device tokens found for PersonIds {PersonIds}", string.Join(", ", personIds));
            return false;
        }

        return await SendNotificationsAsync(tokens, title, body, data);
    }

    /// <summary>
    /// Send push notification to all employees in a company
    /// </summary>
    public async Task<bool> SendNotificationToCompanyAsync(
        string companyId,
        string title,
        string body,
        Dictionary<string, object>? data = null)
    {
        var tokens = await _context.DeviceTokens
            .Where(dt => dt.CompanyId == companyId)
            .Select(dt => dt.Token)
            .ToListAsync();

        if (!tokens.Any())
        {
            _logger.LogWarning("No device tokens found for CompanyId {CompanyId}", companyId);
            return false;
        }

        return await SendNotificationsAsync(tokens, title, body, data);
    }

    /// <summary>
    /// Send notifications via Expo Push Notification Service
    /// </summary>
    private async Task<bool> SendNotificationsAsync(
        List<string> expoPushTokens,
        string title,
        string body,
        Dictionary<string, object>? data = null)
    {
        try
        {
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.Timeout = TimeSpan.FromSeconds(15);
            var cleanedTokens = expoPushTokens
                .Where(t => !string.IsNullOrWhiteSpace(t) && ExpoTokenRegex.IsMatch(t))
                .Distinct()
                .ToList();

            if (!cleanedTokens.Any())
            {
                _logger.LogWarning("No valid Expo push tokens to send.");
                return false;
            }

            var anySuccess = false;
            var tokensToRemove = new HashSet<string>();

            foreach (var chunk in Chunk(cleanedTokens, ExpoChunkSize))
            {
                var messages = chunk.Select(token => new ExpoMessage
                {
                    To = token,
                    Title = title,
                    Body = body,
                    Data = data ?? new Dictionary<string, object>(),
                    Sound = "default",
                    Priority = "high",
                    ChannelId = "default"
                }).ToList();

                var response = await httpClient.PostAsJsonAsync(ExpoApiUrl, messages);

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    AppMetrics.PushNotificationFailures.Add(1);
                    _logger.LogError("Failed to send push notifications. Status: {Status}, Error: {Error}",
                        response.StatusCode, error);
                    continue;
                }

                var resultJson = await response.Content.ReadAsStringAsync();
                _logger.LogInformation("Push notifications sent successfully: {Result}", resultJson);
                var result = JsonSerializer.Deserialize<ExpoPushResponse>(resultJson);
                // Expo answers 200 even when it refuses every phone; each ticket has the real answer.
                anySuccess |= result?.Data == null || result.Data.Any(t => t?.Status?.Equals("error", StringComparison.OrdinalIgnoreCase) != true);
                if (result?.Data == null)
                {
                    continue;
                }

                for (var i = 0; i < result.Data.Count && i < chunk.Count; i++)
                {
                    var ticket = result.Data[i];
                    if (ticket?.Status?.Equals("error", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        var errorCode = ticket.Details?.Error;
                        if (!string.IsNullOrWhiteSpace(errorCode) && errorCode.Equals("DeviceNotRegistered", StringComparison.OrdinalIgnoreCase))
                        {
                            tokensToRemove.Add(chunk[i]);
                        }
                        _logger.LogWarning("Expo push error for token {Token}: {Message} ({Error})", chunk[i], ticket.Message, errorCode);
                    }
                }
            }

            if (tokensToRemove.Any())
            {
                var expiredTokens = await _context.DeviceTokens
                    .Where(dt => tokensToRemove.Contains(dt.Token))
                    .ToListAsync();

                if (expiredTokens.Any())
                {
                    _context.DeviceTokens.RemoveRange(expiredTokens);
                    await _context.SaveChangesAsync();
                }
            }

            return anySuccess;
        }
        catch (Exception ex)
        {
            AppMetrics.PushNotificationFailures.Add(1);
            _logger.LogError(ex, "Error sending push notifications");
            return false;
        }
    }

    private static IEnumerable<List<T>> Chunk<T>(List<T> source, int size)
    {
        for (var i = 0; i < source.Count; i += size)
        {
            yield return source.GetRange(i, Math.Min(size, source.Count - i));
        }
    }

    private static string Day(DateTime wall, string lang) => wall.ToString(lang == "es" ? "d MMM" : "MMM d", CultureFor(lang));

    private static string DayAndTime(DateTime wall, string lang) => wall.ToString(lang == "es" ? "d MMM, h:mm tt" : "MMM d, h:mm tt", CultureFor(lang));

    private static Dictionary<string, string> Range(DateTime first, DateTime last, string lang) => new() { { "start", Day(first, lang) }, { "end", Day(last, lang) } };

    /// <summary>One person, on their phone; by email when the phone can't be reached and the company allows email.</summary>
    private async Task TellPersonAsync(string companyId, int personId, string templateKey, Func<string, Dictionary<string, string>> vars, string type,
        Dictionary<string, object>? more = null)
    {
        var data = new Dictionary<string, object>(more ?? new()) { { "type", type } };
        if (await SendLocalizedNotificationAsync(companyId, new List<int> { personId }, templateKey, vars, data)) return;

        var settings = await SettingsAsync(companyId);
        if (settings is { EmailNotificationsEnabled: false }) return;
        var person = await _context.Persons.AsNoTracking().Where(p => p.CompanyId == companyId && p.PersonId == personId)
            .Select(p => new { p.Email, p.PreferredLanguage }).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(person?.Email)) return;

        var lang = NotificationLocalizer.Normalize(string.IsNullOrWhiteSpace(person.PreferredLanguage) ? settings?.DefaultLanguage : person.PreferredLanguage);
        var (title, body) = _localizer.Get(lang, templateKey, vars(lang));
        await _notificationService.SendEmailAsync(person.Email, title, System.Net.WebUtility.HtmlEncode(body));
    }

    /// <summary>Tells the administrators that somebody deleted their account: push, or email where there is no device.</summary>
    public async Task NotifyPersonLeftAsync(string companyId, string name)
    {
        var admins = await _context.CompanyUsers.AsNoTracking()
            .Where(u => u.CompanyId == companyId && u.IsActive && _context.UserRoles.Any(r =>
                r.CompanyUserId == u.CompanyUserId && r.CompanyId == companyId && r.Role.Name == RoleSeedService.AdminRoleName))
            .Select(u => new
            {
                u.Email,
                PersonId = _context.CompanyUserProfiles.Where(p => p.CompanyUserId == u.CompanyUserId && p.CompanyId == companyId && p.PersonId != null)
                    .Select(p => p.PersonId).FirstOrDefault(),
            })
            .ToListAsync();
        var settings = await SettingsAsync(companyId);
        var vars = new Dictionary<string, string> { ["name"] = name };

        foreach (var admin in admins)
        {
            if (admin.PersonId is { } personId)
                await TellPersonAsync(companyId, personId, "person_left", _ => vars, "person_left");
            else if (settings?.EmailNotificationsEnabled != false && !string.IsNullOrWhiteSpace(admin.Email))
            {
                var (title, body) = _localizer.Get(NotificationLocalizer.Normalize(settings?.DefaultLanguage), "person_left", vars);
                await _notificationService.SendEmailAsync(admin.Email, title, System.Net.WebUtility.HtmlEncode(body));
            }
        }
    }

    private Task<Models.CompanySettings?> SettingsAsync(string companyId) =>
        _context.CompanySettings.AsNoTracking().FirstOrDefaultAsync(s => s.CompanyId == companyId);

    /// <summary>Tells each person once what changed in their published shifts. Shifts already over are left out.</summary>
    public async Task NotifyShiftChangesAsync(string companyId, IReadOnlyList<ShiftChange> changes)
    {
        var settings = await SettingsAsync(companyId);
        var aboutNew = settings?.NotifyOnShiftAssignment != false;
        var aboutChanges = settings?.NotifyOnShiftChanges != false;
        var now = DateTime.UtcNow;
        var companyZone = LineupTime.Resolve(settings?.DefaultTimeZone);
        var zones = (await _context.Locations.AsNoTracking().Where(l => l.CompanyId == companyId).Select(l => new { l.LocationId, l.TimeZone }).ToListAsync())
            .ToDictionary(l => l.LocationId, l => LineupTime.TryResolve(l.TimeZone, out var zone) ? zone : companyZone);
        bool IsOver(ShiftSnapshot s)
        {
            // The web grid saves a night shift with both times on the same date.
            var end = s.End <= s.Start ? s.End.AddDays(1) : s.End;
            return LineupTime.WallToInstantUtc(end, s.LocationId is { } id && zones.TryGetValue(id, out var zone) ? zone : companyZone) <= now;
        }

        var added = changes.Where(c => c.After != null && c.After.PersonId != c.Before?.PersonId).Select(c => c.After!);
        var removed = changes.Where(c => c.Before != null && c.Before.PersonId != c.After?.PersonId).Select(c => c.Before!);
        var moved = changes.Where(c => c.Before != null && c.After != null && c.Before.PersonId == c.After.PersonId).Select(c => c.After!);

        var news = (aboutNew ? added.Select(s => (Shift: s, Kind: "shift_assigned")) : Enumerable.Empty<(ShiftSnapshot Shift, string Kind)>())
            .Concat(aboutChanges ? moved.Select(s => (Shift: s, Kind: "shift_changed")).Concat(removed.Select(s => (Shift: s, Kind: "shift_cancelled"))) : Enumerable.Empty<(ShiftSnapshot Shift, string Kind)>())
            .Where(x => !IsOver(x.Shift));

        foreach (var person in news.GroupBy(x => x.Shift.PersonId))
        {
            var items = person.ToList();
            var first = items.Min(x => x.Shift.Start);
            var last = items.Max(x => x.Shift.Start);
            var template = items.Count == 1 ? items[0].Kind : items.All(x => x.Kind == "shift_assigned") ? "schedule_published" : "schedule_updated";
            try
            {
                await TellPersonAsync(companyId, person.Key, template,
                    lang => items.Count == 1 ? new() { { "date", DayAndTime(first, lang) } } : Range(first, last, lang), template);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Person {PersonId} was not told about their shifts.", person.Key);
            }
        }
    }

    /// <summary>
    /// Notify when a shift is assigned to a person.
    /// </summary>
    public async Task NotifyShiftAssignedAsync(string companyId, int personId, int shiftId, DateTime startDate)
    {
        if ((await SettingsAsync(companyId))?.NotifyOnShiftAssignment == false) return;
        await TellPersonAsync(companyId, personId, "shift_assigned", lang => new() { { "date", DayAndTime(startDate, lang) } }, "shift_assigned");
    }

    /// <summary>
    /// Tell the previous person that someone else has the shift now.
    /// </summary>
    public async Task NotifyShiftCoveredAsync(string companyId, int personId, int shiftId, DateTime startDate, string coveredBy)
    {
        if ((await SettingsAsync(companyId))?.NotifyOnShiftChanges == false) return;
        await TellPersonAsync(companyId, personId, "shift_covered",
            lang => new() { { "date", DayAndTime(startDate, lang) }, { "name", coveredBy } }, "shift_covered");
    }

    /// <summary>
    /// Tell the person whether their time off was approved. The days are calendar days.
    /// </summary>
    public async Task NotifyTimeOffDecidedAsync(string companyId, int personId, DateTime firstDay, DateTime lastDay, bool approved)
    {
        if ((await SettingsAsync(companyId))?.NotifyOnTimeOffApproval == false) return;
        var template = approved ? "time_off_approved" : "time_off_denied";
        await TellPersonAsync(companyId, personId, template, lang => Range(firstDay, lastDay, lang), template);
    }

    /// <summary>
    /// Tell the person that time off they had approved no longer is.
    /// </summary>
    public async Task NotifyTimeOffUndoneAsync(string companyId, int personId, DateTime firstDay, DateTime lastDay)
    {
        if ((await SettingsAsync(companyId))?.NotifyOnTimeOffApproval == false) return;
        await TellPersonAsync(companyId, personId, "time_off_undone", lang => Range(firstDay, lastDay, lang), "time_off_undone");
    }

    /// <summary>
    /// The email or text message that offers a shift. The times are the digits on the site's clock.
    /// </summary>
    public (string Subject, string Body) ShiftOfferMessage(string? language, DateTime start, DateTime end)
    {
        var lang = NotificationLocalizer.Normalize(language);
        return _localizer.Get(lang, "shift_offer_email", new Dictionary<string, string>
        {
            { "date", DayAndTime(start, lang) }, { "end", end.ToString("h:mm tt", CultureFor(lang)) },
        });
    }

    /// <summary>
    /// Tell whoever offered a shift how it was answered; by email when they are not on the list of people.
    /// </summary>
    public async Task NotifyShiftOfferAnswerAsync(string companyId, int? personId, string? companyUserId, string template, string name, DateTime start, int shiftId)
    {
        var settings = await SettingsAsync(companyId);
        if (settings?.NotifyOnReplacementRequest == false) return;
        Dictionary<string, string> Vars(string lang) => new() { { "name", name }, { "date", DayAndTime(start, lang) } };
        if (personId is { } id)
        {
            await TellPersonAsync(companyId, id, template, Vars, "shift_offer_answer", new() { { "shiftId", shiftId } });
            return;
        }

        if (settings is { EmailNotificationsEnabled: false }) return;
        var email = await _context.CompanyUsers.AsNoTracking().Where(u => u.CompanyId == companyId && u.CompanyUserId == companyUserId)
            .Select(u => u.Email).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(email)) return;
        var lang = NotificationLocalizer.Normalize(settings?.DefaultLanguage);
        var (title, body) = _localizer.Get(lang, template, Vars(lang));
        await _notificationService.SendEmailAsync(email, title, System.Net.WebUtility.HtmlEncode(body));
    }

    /// <summary>
    /// Offer an open shift to someone. False when it didn't reach their phone.
    /// </summary>
    public Task<bool> OfferShiftAsync(string companyId, int personId, DateTime start) =>
        SendLocalizedNotificationAsync(companyId, new List<int> { personId }, "shift_open",
            lang => new() { { "date", DayAndTime(start, lang) } }, new Dictionary<string, object> { { "type", "shift_open" } });
}

/// <summary>
/// Expo push notification message format
/// </summary>
public class ExpoMessage
{
    [JsonPropertyName("to")]
    public string To { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;

    [JsonPropertyName("data")]
    public Dictionary<string, object> Data { get; set; } = new();

    [JsonPropertyName("sound")]
    public string Sound { get; set; } = "default";

    [JsonPropertyName("priority")]
    public string Priority { get; set; } = "high";

    [JsonPropertyName("channelId")]
    public string? ChannelId { get; set; }

    [JsonPropertyName("badge")]
    public int? Badge { get; set; }
}

public class ExpoPushResponse
{
    [JsonPropertyName("data")]
    public List<ExpoPushTicket>? Data { get; set; }
}

public class ExpoPushTicket
{
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("details")]
    public ExpoPushTicketDetails? Details { get; set; }
}

public class ExpoPushTicketDetails
{
    [JsonPropertyName("error")]
    public string? Error { get; set; }
}
