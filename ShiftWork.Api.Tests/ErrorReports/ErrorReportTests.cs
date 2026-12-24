using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.ErrorReports;

public class ReportScrubberTests
{
    [Theory]
    [InlineData("no user ana.peña+1@x.co found", "no user [email] found")]
    [InlineData("Authorization: Bearer abc.def-ghi", "Authorization: Bearer [token]")]
    [InlineData("GET https://api.loqzen.com/api/x?pin=4321&q=ana failed", "GET https://api.loqzen.com/api/x failed")]
    [InlineData("call +15550100123 now", "call +[number] now")]
    [InlineData("PIN 4321 refused", "PIN [number] refused")]
    [InlineData("at 40.712800,-74.006000", "at [number],[number]")]
    [InlineData("Unexpected identifier \"Ana Peña\"", "Unexpected identifier \"[text]\"")]
    [InlineData("at punch (index.bundle:1234:56789)", "at punch (index.bundle:1234:56789)")]
    [InlineData("company 3f2504e0-4f89-11d3-9a0c-0305e82c3301", "company [id]")]
    public void TakesOutWhatCouldSayWhoOrWhere(string raw, string clean) => Assert.Equal(clean, ReportScrubber.Clean(raw));

    [Fact]
    public void ATokenIsTakenOut()
    {
        // Built here, so the file holds nothing that looks like a real token.
        static string Part(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var token = string.Join('.', Part("{\"alg\":\"HS256\"}"), Part("{\"sub\":\"1\"}"), Part("made-up"));
        Assert.Equal("token [token] expired", ReportScrubber.Clean($"token {token} expired"));
    }
}

public class ErrorReportTests : IDisposable
{
    private readonly ShiftWorkContext _db;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly List<AccountEmail> _mail = new();
    private readonly ErrorReportAlerts _alerts;
    private readonly ErrorReportService _sut;

    public ErrorReportTests()
    {
        var name = Guid.NewGuid().ToString();
        _db = new ShiftWorkContext(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(name).Options);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ErrorReports:Email"] = "dev@x.com" }).Build();
        _alerts = new ErrorReportAlerts(settings, _mail.Add, _clock, NullLogger<ErrorReportAlerts>.Instance);
        _sut = new ErrorReportService(_db, _alerts, _clock);
    }

    public void Dispose() => _db.Dispose();

    private static ErrorReportRequest Report(string message = "undefined is not a function", string version = "1.0.0", string screen = "/(tabs)/dashboard") =>
        new("mobile", version, "android", "14", "Pixel 8", screen, message, "at punch (index.bundle:1:200)", true);

    [PostgresFact]
    public async Task TheSameErrorOfTheSameVersion_IsCountedOnOneRow()
    {
        await _sut.RecordAsync(Report(), null);
        _clock.Advance(TimeSpan.FromHours(1));
        await _sut.RecordAsync(Report(), "A");
        var row = _db.ErrorReports.AsNoTracking().Single();
        Assert.Equal((2, "A"), (row.Count, row.CompanyId));
        Assert.True(row.LastSeen > row.FirstSeen);
        await _sut.RecordAsync(Report(version: "1.0.1"), null);
        Assert.Equal(2, _db.ErrorReports.Count());
        Assert.Single(_mail); // one new kind of error, one email
        Assert.Equal("dev@x.com", _mail[0].To);
    }

    [PostgresFact]
    public async Task WhatArrivesIsScrubbedAndCut()
    {
        await _sut.RecordAsync(new("mobile", new string('1', 100), "android", "14", "Pixel 8", "/people/1234?name=ana", "no ana@x.com <b> " + new string('x', 5000), new string('y', 50_000), false), null);
        var row = _db.ErrorReports.AsNoTracking().Single();
        Assert.DoesNotContain("ana@x.com", row.Message);
        Assert.Equal("/people/[id]", row.Screen);
        Assert.Equal((500, 4000, 30), (row.Message.Length, row.Stack!.Length, row.AppVersion.Length));
        Assert.DoesNotContain("<b>", _mail.Single().Body);
    }

    [PostgresFact]
    public async Task OnlyAFewEmailsAnHour_AndTheRestAreSummed()
    {
        for (var i = 0; i < 9; i++) await _sut.RecordAsync(Report($"error {(char)('a' + i)}"), null);
        Assert.Equal(5, _mail.Count);
        _alerts.Flush();
        Assert.Equal(5, _mail.Count);
        _clock.Advance(TimeSpan.FromHours(1));
        _alerts.Flush();
        Assert.Equal(6, _mail.Count);
        Assert.Contains("4", _mail[^1].Subject);
    }

    [PostgresFact]
    public async Task OneAddressCannotUseUpTheDay()
    {
        var perAddress = new ErrorRowsPerAddress(_clock);
        var sut = new ErrorReportService(_db, _alerts, _clock, perAddress);
        for (var i = 0; i < ErrorRowsPerAddress.RowsPerDay + 5; i++) await sut.RecordAsync(Report($"error {new string('a', i + 1)}"), null, "10.0.0.1");
        Assert.Equal(ErrorRowsPerAddress.RowsPerDay, _db.ErrorReports.Count());
        await sut.RecordAsync(Report("from another place"), null, "10.0.0.2");
        Assert.Equal(ErrorRowsPerAddress.RowsPerDay + 1, _db.ErrorReports.Count());
        await sut.RecordAsync(Report("error a"), null, "10.0.0.1"); // a repeat is still counted
        Assert.Equal(2, _db.ErrorReports.AsNoTracking().Single(r => r.Message == "error a").Count);
    }

    [PostgresFact]
    public async Task ADayHasALimitOfRows()
    {
        _db.ErrorReports.AddRange(Enumerable.Range(0, ErrorReportService.RowsPerDay).Select(i => new ErrorReport
        {
            App = "mobile", AppVersion = "1", Platform = "ios", Message = "m", Fingerprint = $"f{i}", FirstSeen = _clock.GetUtcNow().UtcDateTime, LastSeen = _clock.GetUtcNow().UtcDateTime, Count = 1,
        }));
        _db.SaveChanges();
        await _sut.RecordAsync(Report(), null);
        Assert.Equal(ErrorReportService.RowsPerDay, _db.ErrorReports.Count());
        _clock.Advance(TimeSpan.FromDays(1));
        await _sut.RecordAsync(Report(), null);
        Assert.Equal(ErrorReportService.RowsPerDay + 1, _db.ErrorReports.Count());
    }

    [PostgresFact]
    public async Task AnUnknownApp_IsIgnored()
    {
        await _sut.RecordAsync(Report() with { App = "somebody" }, null);
        Assert.Empty(_db.ErrorReports);
    }
}
