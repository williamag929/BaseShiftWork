using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.WorkedTime;

/// <summary>Saving the settings page, also from two screens at once.</summary>
public sealed class SettingsSaveTests
{
    private const string CompanyId = "77";
    private readonly string _database = Guid.NewGuid().ToString();

    public SettingsSaveTests()
    {
        using var db = Context();
        db.CompanySettings.Add(new CompanySettings { CompanyId = CompanyId, AutoDeductBreakMinutes = 30 });
        db.SaveChanges();
    }

    // Slow saves, so that two of them really overlap.
    private sealed class Slow : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await Task.Delay(300, cancellationToken);
            return result;
        }
    }

    private ShiftWorkContext Context(bool slow = false)
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
        if (slow) options.AddInterceptors(new Slow());
        return new ShiftWorkContext(options.Options);
    }

    private static CompanySettingsController Controller(ShiftWorkContext db) => new(
        new CompanySettingsService(db), new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper(),
        new Mock<IKioskAdminPasswordService>().Object, new BreakRuleService(db, new CompanyTimeZoneService(db), TimeProvider.System));

    // As the page does: what was read, with only the break left out unless it was changed, goes back with one thing different.
    private async Task<CompanySettingsDto> Read()
    {
        await using var db = Context();
        var settings = (CompanySettingsDto)((OkObjectResult)(await Controller(db).GetSettings(CompanyId)).Result!).Value!;
        (settings.AutoDeductBreakMinutes, settings.AutoDeductBreakOnceADay, settings.AutoDeductBreakMinHours, settings.AutoDeductBreakFrom) = (null, null, null, null);
        return settings;
    }

    private async Task<IActionResult?> Save(Action<CompanySettingsDto> change, bool slow = false)
    {
        var settings = await Read();
        change(settings);
        await using var db = Context(slow);
        return (await Controller(db).UpdateSettings(CompanyId, settings)).Result;
    }

    [Fact]
    public async Task ASaveWithoutTheBreak_LeavesItAsItIs()
    {
        Assert.IsType<OkObjectResult>(await Save(s => s.AutoDeductBreakMinutes = 45));

        Assert.IsType<OkObjectResult>(await Save(s => s.DefaultLanguage = "es"));

        await using var db = Context();
        Assert.Equal(new[] { 30, 45 }, await db.BreakRuleVersions.OrderBy(v => v.EffectiveFrom).Select(v => v.Minutes).ToListAsync());
        Assert.Equal(45, (await db.CompanySettings.SingleAsync()).AutoDeductBreakMinutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(987654)]
    public async Task TheRowSaved_IsTheStoredOne_WhateverTheRequestCallsIt(int sent)
    {
        int stored;
        await using (var db = Context()) stored = (await db.CompanySettings.SingleAsync()).SettingsId;

        Assert.IsType<OkObjectResult>(await Save(s => (s.SettingsId, s.DefaultLanguage) = (sent, "es")));

        await using var check = Context();
        var row = await check.CompanySettings.SingleAsync();
        Assert.Equal((stored, CompanyId, "es"), (row.SettingsId, row.CompanyId, row.DefaultLanguage));
    }

    [PostgresFact]
    public async Task SavesSentAtTheSameTime_AreAllAccepted()
    {
        var saves = Enumerable.Range(0, 5).Select(i => Save(s => s.AutoDeductBreakMinutes = 40 + i, slow: true));

        Assert.All(await Task.WhenAll(saves), result => Assert.IsType<OkObjectResult>(result));

        await using var db = Context();
        Assert.Equal(2, await db.BreakRuleVersions.CountAsync());
    }
}
