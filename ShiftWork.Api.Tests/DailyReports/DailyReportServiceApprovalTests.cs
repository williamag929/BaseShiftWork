using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.DailyReports;

public class DailyReportServiceApprovalTests : IDisposable
{
    private static readonly ActingPerson Manager = new(9, "cu-9");
    private readonly WorkedTimeWorld _w = new();
    private readonly Mock<IProcoreService> _procore = new();

    public DailyReportServiceApprovalTests()
    {
        _procore.Setup(p => p.GetConnectionAsync(CompanyId)).ReturnsAsync(new ProcoreConnection { CompanyId = CompanyId, Enabled = true, AutoPushOnSubmit = true, TimesheetSyncEnabled = true });
        _procore.Setup(p => p.PushDailyReportManpowerAsync(CompanyId, It.IsAny<Guid>())).ReturnsAsync(new ProcoreSyncResultDto { Success = true, Status = "Pushed" });
        _procore.Setup(p => p.PushDailyReportTimesheetsAsync(CompanyId, It.IsAny<Guid>())).ReturnsAsync(new ProcoreSyncResultDto { Success = true, Status = "Pushed" });
    }

    public void Dispose() => _w.Dispose();

    private DailyReportService Sut(ShiftWork.Api.Data.ShiftWorkContext? db = null) =>
        new(db ?? _w.Db, new Mock<IWeatherService>().Object, _procore.Object, _w.Service(), NullLogger<DailyReportService>.Instance);

    private async Task<Guid> Report(string status)
    {
        await _w.Db.SaveChangesAsync();
        var report = await Sut().GetOrCreateAsync(CompanyId, SiteA, Day(1, 5));
        report.Status = status;
        await _w.Db.SaveChangesAsync();
        return report.ReportId;
    }

    private void Pushes(int times) => _procore.Verify(p => p.PushDailyReportManpowerAsync(CompanyId, It.IsAny<Guid>()), Times.Exactly(times));

    [Fact]
    public async Task Submit_DoesNotPushToProcore()
    {
        var result = await Sut().UpdateAsync(await Report("Draft"), CompanyId, null, "Submitted", 5);
        Assert.Equal("Submitted", result.Report!.Status);
        Pushes(0);
    }

    [Fact]
    public async Task Approve_PushesOnce()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);
        var id = await Report("Submitted");

        var result = await Sut().ApproveAsync(id, CompanyId, Manager);

        Assert.Equal("Approved", result.Report!.Status);
        Assert.Equal(8.0m, result.Report.TotalHours);
        Pushes(1);
        _procore.Verify(p => p.PushDailyReportTimesheetsAsync(CompanyId, id), Times.Once);
    }

    [Fact]
    public async Task Approve_Draft_NeedsNoForeman()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15, 30), SiteA);

        var result = await Sut().ApproveAsync(await Report("Draft"), CompanyId, Manager);

        Assert.Equal("Approved", result.Report?.Status);
        Assert.Equal(8.0m, result.Report!.TotalHours);
        Assert.Null(result.Report.SubmittedByPersonId);
        Pushes(1);
    }

    [Fact]
    public async Task Approve_Twice_DoesNotPushAgain()
    {
        var id = await Report("Submitted");
        await Sut().ApproveAsync(id, CompanyId, Manager);
        Assert.Equal(409, (await Sut().ApproveAsync(id, CompanyId, Manager)).StatusCode);
        Pushes(1);
    }

    [Fact]
    public async Task Approve_AtTheSameMoment_PushesOnce()
    {
        var id = await Report("Submitted");
        await using var second = _w.NewContext();
        await second.LocationDailyReports.SingleAsync(r => r.ReportId == id);

        await Sut().ApproveAsync(id, CompanyId, Manager);
        var late = await Sut(second).ApproveAsync(id, CompanyId, Manager);

        Assert.Equal(409, late.StatusCode);
        Pushes(1);
    }

    [Fact]
    public async Task Approve_FromAnotherCompany_IsNotFound() =>
        Assert.Equal(404, (await Sut().ApproveAsync(await Report("Submitted"), "88", Manager)).StatusCode);

    [Fact]
    public async Task Update_WithStatusApproved_IsRefused()
    {
        var result = await Sut().UpdateAsync(await Report("Submitted"), CompanyId, null, "Approved", 5);
        Assert.Equal((400, "Use approve."), (result.StatusCode, result.Error));
    }

    [Fact]
    public async Task Update_ApprovedReport_IsRefused()
    {
        var id = await Report("Approved");
        Assert.Equal(409, (await Sut().UpdateAsync(id, CompanyId, "changed", "Draft", 5)).StatusCode);
        Assert.Null(_w.Db.LocationDailyReports.Single().Notes);
    }

    [Fact]
    public async Task Update_SubmittedReport_CanGoBackToDraft()
    {
        var result = await Sut().UpdateAsync(await Report("Submitted"), CompanyId, "fix", "Draft", 5);
        Assert.Equal("Draft", result.Report!.Status);
    }

    [Fact]
    public async Task Approve_ProcoreFails_ReportStaysApproved()
    {
        _procore.Setup(p => p.PushDailyReportManpowerAsync(CompanyId, It.IsAny<Guid>())).ThrowsAsync(new HttpRequestException("down"));

        Assert.Equal(200, (await Sut().ApproveAsync(await Report("Submitted"), CompanyId, Manager)).StatusCode);
        await using var fresh = _w.NewContext();
        Assert.Equal("Approved", fresh.LocationDailyReports.Single().Status);
    }
}
