using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IErrorReportService
    {
        /// <summary>The company of the report, only when the caller's token or tablet key shows it.</summary>
        Task<string?> CompanyOfAsync(ClaimsPrincipal user, string? claimed, string? kioskKey);
        Task RecordAsync(ErrorReportRequest report, string? companyId, string? address = null);
    }

    /// <summary>How many new rows one address made today, so that nobody uses up the day for everybody. Kept in memory only.</summary>
    public class ErrorRowsPerAddress
    {
        public const int RowsPerDay = 50;
        private readonly TimeProvider _clock;
        private readonly Dictionary<string, int> _rows = new();
        private DateTime _day;

        public ErrorRowsPerAddress(TimeProvider clock) => _clock = clock;

        public bool Take(string address)
        {
            lock (_rows)
            {
                var today = _clock.GetUtcNow().UtcDateTime.Date;
                if (today != _day) { _rows.Clear(); _day = today; }
                var made = _rows.GetValueOrDefault(address);
                if (made >= RowsPerDay) return false;
                _rows[address] = made + 1;
                return true;
            }
        }
    }

    public class ErrorReportService : IErrorReportService
    {
        /// <summary>New rows a day, over everybody. Repeats of a kind already seen are only counted.</summary>
        public const int RowsPerDay = 500;

        private static readonly Regex Unsafe = new(@"[^A-Za-z0-9._ ()+,\-]", RegexOptions.NonBacktracking);
        private static readonly Regex Numbers = new(@"[0-9]+", RegexOptions.NonBacktracking);
        private static readonly Regex Positions = new(@"(:[0-9]+)+", RegexOptions.NonBacktracking);
        private static readonly Regex IdSegment = new(@"^([0-9]+|[0-9a-fA-F\-]{16,}|[A-Za-z0-9_\-]{20,})$", RegexOptions.NonBacktracking);

        private readonly ShiftWorkContext _db;
        private readonly ErrorReportAlerts _alerts;
        private readonly TimeProvider _clock;

        private readonly ErrorRowsPerAddress? _perAddress;

        public ErrorReportService(ShiftWorkContext db, ErrorReportAlerts alerts, TimeProvider clock, ErrorRowsPerAddress? perAddress = null)
        {
            _perAddress = perAddress;
            _db = db;
            _alerts = alerts;
            _clock = clock;
        }

        public async Task<string?> CompanyOfAsync(ClaimsPrincipal user, string? claimed, string? kioskKey)
        {
            if (!string.IsNullOrEmpty(kioskKey))
            {
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kioskKey)));
                return await _db.KioskDevices.Where(d => d.KeyHash == hash && d.RevokedAt == null).Select(d => d.CompanyId).FirstOrDefaultAsync();
            }
            if (UserClaims.AccountId(user) is { } account)
            {
                if (string.IsNullOrEmpty(claimed)) return null;
                var belongs = await _db.Persons.AnyAsync(p => p.CompanyId == claimed && p.AccountId == account)
                    || await _db.CompanyUsers.AnyAsync(u => u.CompanyId == claimed && u.AccountId == account && u.IsActive);
                return belongs ? claimed : null;
            }
            // The older phone token names its company itself.
            return user.Identity?.IsAuthenticated == true ? user.FindFirst("companyId")?.Value : null;
        }

        public async Task RecordAsync(ErrorReportRequest report, string? companyId, string? address = null)
        {
            var app = report.App?.Trim().ToLowerInvariant();
            if (app is not ("mobile" or "kiosk")) return;

            var now = _clock.GetUtcNow().UtcDateTime;
            var row = new ErrorReport
            {
                App = app,
                AppVersion = Plain(report.AppVersion, 30) ?? "unknown",
                Platform = Plain(report.Platform, 20) ?? "unknown",
                OsVersion = Plain(report.OsVersion, 30),
                DeviceModel = Plain(report.DeviceModel, 100),
                Screen = ScreenName(report.Screen),
                Message = Scrubbed(report.Message, 500) ?? "(no message)",
                Stack = Scrubbed(report.Stack, 4000),
                Fatal = report.Fatal,
                CompanyId = companyId,
                FirstSeen = now,
                LastSeen = now,
                Count = 1,
            };
            row.Fingerprint = FingerprintOf(row);

            if (await CountAgainAsync(row)) return;
            var today = now.Date;
            if (await _db.ErrorReports.CountAsync(r => r.FirstSeen >= today) >= RowsPerDay) return;
            if (address != null && _perAddress?.Take(address) == false) return;
            var isNew = !await _db.ErrorReports.AnyAsync(r => r.Fingerprint == row.Fingerprint);
            _db.ErrorReports.Add(row);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // The same error arrived twice at once, and the other one made the row.
                _db.Entry(row).State = EntityState.Detached;
                await CountAgainAsync(row);
                return;
            }
            if (isNew) _alerts.Add(row);
        }

        private async Task<bool> CountAgainAsync(ErrorReport row)
        {
            var company = row.CompanyId;
            var seen = row.LastSeen;
            return await _db.ErrorReports.Where(r => r.Fingerprint == row.Fingerprint && r.AppVersion == row.AppVersion)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Count, r => r.Count + 1)
                    .SetProperty(r => r.LastSeen, seen)
                    .SetProperty(r => r.CompanyId, r => company ?? r.CompanyId)) > 0;
        }

        private static string FingerprintOf(ErrorReport row)
        {
            var message = Numbers.Replace(row.Message.Split('\n')[0], "0");
            var frames = string.Join("|", (row.Stack ?? "").Split('\n').Take(3).Select(line => Positions.Replace(line.Trim(), "")));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{row.App}|{message}|{frames}")));
        }

        private static string? Plain(string? text, int limit)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var clean = Unsafe.Replace(Cut(text.Trim(), limit), "");
            return clean.Length == 0 ? null : clean;
        }

        private static string? Scrubbed(string? text, int limit) =>
            // Cut before and after: a huge text is not worth reading, and scrubbing can make it longer.
            string.IsNullOrWhiteSpace(text) ? null : Cut(ReportScrubber.Clean(Cut(text.Trim(), limit * 2).Replace("\0", "")), limit);

        private static string? ScreenName(string? screen)
        {
            if (string.IsNullOrWhiteSpace(screen)) return null;
            var path = Cut(screen.Trim(), 400).Split('?', '#')[0];
            var named = string.Join("/", path.Split('/').Select(part => IdSegment.IsMatch(part) ? "[id]" : part));
            return Cut(ReportScrubber.Clean(named), 200);
        }

        private static string Cut(string text, int limit) => text.Length <= limit ? text : text[..limit];
    }
}
