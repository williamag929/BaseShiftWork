using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Procore;

public class ProcoreHoursTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    private readonly RecordingHandler _http = new();
    private readonly Guid _reportId = Guid.NewGuid();

    public ProcoreHoursTests()
    {
        _w.Db.Locations.Local.Single(l => l.LocationId == SiteA).ExternalCode = "project-1";
        _w.Db.ProcoreConnections.Add(new ProcoreConnection
        {
            CompanyId = CompanyId, Enabled = true, TimesheetSyncEnabled = true, BaseUrl = "https://procore.test",
            AccessToken = "token", TokenExpiresAt = DateTime.UtcNow.AddHours(1),
        });
        _w.Db.LocationDailyReports.Add(new LocationDailyReport
        {
            ReportId = _reportId, CompanyId = CompanyId, LocationId = SiteA, ReportDate = Day(1, 5), Status = "Approved",
        });
    }

    public void Dispose() => _w.Dispose();

    private async Task<ProcoreService> Sut()
    {
        await _w.Db.SaveChangesAsync();
        return new ProcoreService(_w.Db, new Factory(_http), _w.Service(), NullLogger<ProcoreService>.Instance, new ShiftWork.Api.Helpers.ProcoreSecrets("a-test-key-that-is-long-enough-0000000000"), new ShiftWork.Api.Helpers.ProcoreHosts("procore.test"));
    }

    [Fact]
    public async Task Procore_ManpowerPayload_HasHoursPerCostCode()
    {
        _w.Db.CostCodes.Add(new CostCode { CostCodeId = 700, CompanyId = CompanyId, Code = "07-500", Name = "Membrane", ExternalCode = "pc-700" });
        _w.Db.Areas.Local.Single(a => a.AreaId == AreaA).CostCodeId = 700;
        _w.Schedule(5, Wall(1, 5, 7), Wall(1, 5, 15, 30), SiteA, AreaA);
        _w.Punch(5, "ClockIn", Utc(1, 5, 7), SiteA);
        _w.Punch(5, "ClockOut", Utc(1, 5, 15, 30), SiteA);
        _w.Worked(6, Utc(1, 5, 14), Utc(1, 5, 22), SiteA);

        var result = await (await Sut()).PushDailyReportManpowerAsync(CompanyId, _reportId);

        Assert.True(result.Success, result.Message);
        var logs = _http.Bodies.Select(b => b.GetProperty("manpower_log")).ToList();
        Assert.Equal(2, logs.Count);
        var coded = Assert.Single(logs, l => l.TryGetProperty("cost_code_id", out _));
        Assert.Equal("pc-700", coded.GetProperty("cost_code_id").GetString());
        Assert.Equal(8m, coded.GetProperty("hours").GetDecimal());
        Assert.Equal(1, coded.GetProperty("num_workers").GetInt32());
        Assert.Equal("Pushed from Loqzen", coded.GetProperty("notes").GetString());
        Assert.Equal(7.5m, logs.Single(l => !l.TryGetProperty("cost_code_id", out _)).GetProperty("hours").GetDecimal());
    }

    [Fact]
    public async Task Procore_TimecardPayload_HasHoursPerMappedPerson()
    {
        _w.Person(5, "Ana");
        _w.Person(6, "Not mapped");
        _w.Db.Persons.Local.Single(p => p.PersonId == 5).ExternalCode = "party-5";
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);
        _w.Worked(6, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);

        var result = await (await Sut()).PushDailyReportTimesheetsAsync(CompanyId, _reportId);

        Assert.True(result.Success, result.Message);
        var entry = Assert.Single(_http.Bodies).GetProperty("timecard_entry");
        Assert.Equal("party-5", entry.GetProperty("party_id").GetString());
        Assert.Equal(8m, entry.GetProperty("hours").GetDecimal());
        Assert.Equal("2027-01-05", entry.GetProperty("date").GetString());
    }

    [Fact]
    public async Task ManualSync_UnapprovedReport_IsSkipped()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);
        _w.Db.LocationDailyReports.Local.Single().Status = "Submitted";
        var sut = await Sut();

        Assert.Equal("Approve the report first.", (await sut.PushDailyReportManpowerAsync(CompanyId, _reportId)).Message);
        Assert.Equal("Approve the report first.", (await sut.PushDailyReportTimesheetsAsync(CompanyId, _reportId)).Message);
        Assert.Empty(_http.Bodies);
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<JsonElement> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone());
            return new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{}") };
        }
    }
}
