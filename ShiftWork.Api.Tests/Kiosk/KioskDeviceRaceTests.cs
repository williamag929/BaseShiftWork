using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

/// <summary>A tablet's code and its switch-off used at the same moment, each call with its own context.</summary>
public class KioskDeviceRaceTests
{
    private const string Company = "race-co";
    private readonly string _database = Guid.NewGuid().ToString();

    /// <summary>Runs something between the load and the first save of one context.</summary>
    private sealed class BeforeFirstSave : SaveChangesInterceptor
    {
        private Func<Task>? _action;
        public BeforeFirstSave(Func<Task> action) => _action = action;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var action = Interlocked.Exchange(ref _action, null);
            if (action != null) await action();
            return result;
        }
    }

    private ShiftWorkContext Context(IInterceptor? interceptor = null)
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database);
        if (interceptor != null) options.AddInterceptors(interceptor);
        return new ShiftWorkContext(options.Options);
    }

    private async Task<(int Id, string Code)> NewCodeAsync()
    {
        using var context = Context();
        context.Companies.Add(new Company { CompanyId = Company, Name = "R", Address = "", PhoneNumber = "", Email = "r@example.test", TimeZone = "UTC" });
        await context.SaveChangesAsync();
        var code = await new KioskDeviceService(context).CreateAsync(Company, "Door");
        return (code.KioskDeviceId, code.Code);
    }

    [Fact]
    public async Task SwitchingOffWhileTheCodeIsBeingUsed_StillSwitchesItOff()
    {
        var (id, code) = await NewCodeAsync();
        using var tablet = Context();
        using var web = Context(new BeforeFirstSave(async () => await new KioskDeviceService(tablet).ActivateAsync(code, null)));

        Assert.True(await new KioskDeviceService(web).RevokeAsync(Company, id));

        using var check = Context();
        var device = await check.KioskDevices.SingleAsync();
        Assert.NotNull(device.RevokedAt);
        Assert.NotNull(device.ActivatedAt);
    }

    [Fact]
    public async Task TwoTabletsUsingOneCodeAtOnce_OnlyOneGetsAKey()
    {
        var (_, code) = await NewCodeAsync();
        // Both have read the code before either saves.
        var arrived = 0;
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Meet()
        {
            if (Interlocked.Increment(ref arrived) == 2) both.SetResult();
            await both.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        using var first = Context(new BeforeFirstSave(Meet));
        using var second = Context(new BeforeFirstSave(Meet));

        var results = await Task.WhenAll(
            Task.Run(() => new KioskDeviceService(first).ActivateAsync(code, null)),
            Task.Run(() => new KioskDeviceService(second).ActivateAsync(code, null)));

        Assert.Equal(1, results.Count(r => r.Status == KioskActivationStatus.Ok));
        Assert.Equal(1, results.Count(r => r.Status == KioskActivationStatus.InvalidCode));
    }
}
