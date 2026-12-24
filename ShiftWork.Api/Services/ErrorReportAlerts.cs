using System;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services.Accounts;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// Emails a new kind of error to ErrorReports:Email, a few an hour, and counts the rest into one more.
    /// The count lives in memory: a restart starts it again.
    /// </summary>
    public class ErrorReportAlerts
    {
        public const int PerHour = 5;
        private const string Kind = "error_report";

        private readonly IConfiguration _configuration;
        private readonly Action<AccountEmail> _send;
        private readonly TimeProvider _clock;
        private readonly ILogger<ErrorReportAlerts> _logger;
        private readonly object _gate = new();
        private DateTimeOffset _hour;
        private int _sent, _held;

        public ErrorReportAlerts(IConfiguration configuration, Action<AccountEmail> send, TimeProvider clock, ILogger<ErrorReportAlerts> logger)
        {
            _configuration = configuration;
            _send = send;
            _clock = clock;
            _logger = logger;
        }

        public void Add(ErrorReport report)
        {
            _logger.LogWarning("New app error: {App} {AppVersion} {Platform} {Fingerprint} on {Screen}: {Message}",
                report.App, report.AppVersion, report.Platform, report.Fingerprint, report.Screen, report.Message);
            lock (_gate)
            {
                Roll();
                if (To is not { } to) return;
                if (_sent >= PerHour)
                {
                    _held++;
                    return;
                }
                _sent++;
                var body = $"""
                    <p>{Html(report.App)} {Html(report.AppVersion)}, {Html(report.Platform)} {Html(report.OsVersion)}, {Html(report.DeviceModel)}</p>
                    <p>Screen: {Html(report.Screen)}. {(report.Fatal ? "Fatal." : "Not fatal.")}</p>
                    <p>{Html(report.Message)}</p>
                    <pre style="white-space:pre-wrap">{Html(report.Stack)}</pre>
                    <p>Fingerprint {report.Fingerprint}</p>
                    """;
                _send(new AccountEmail(Kind, to, $"Loqzen: new error in {report.App} {report.AppVersion}", body));
            }
        }

        /// <summary>Sends the sum of what was held back, once its hour is over.</summary>
        public void Flush()
        {
            lock (_gate) Roll();
        }

        private string? To => _configuration["ErrorReports:Email"]?.Trim() is { Length: > 0 } to ? to : null;

        private static string Html(string? text) => WebUtility.HtmlEncode(text ?? "");

        private void Roll()
        {
            var now = _clock.GetUtcNow();
            if (now - _hour < TimeSpan.FromHours(1)) return;
            _hour = now;
            _sent = 0;
            if (_held == 0 || To is not { } to) return;
            _send(new AccountEmail(Kind, to, $"Loqzen: {_held} more new errors", $"<p>{_held} more new errors arrived in the last hour. They are in the ErrorReports table.</p>"));
            _sent = 1;
            _held = 0;
        }
    }
}
