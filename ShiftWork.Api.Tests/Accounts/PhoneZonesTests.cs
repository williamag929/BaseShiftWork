using System.Text.RegularExpressions;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.Accounts;

/// <summary>Sign-up refuses a zone the server does not know, so it has to know every one the phone offers.</summary>
public class PhoneZonesTests
{
    [Fact]
    public void EveryZoneThePhoneOffers_IsKnownToTheServer()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "ShiftWork.Mobile", "utils", "zones.ts"))) folder = folder.Parent;
        Assert.NotNull(folder);

        // The phone's own list, so that there is only one.
        var zones = Regex.Match(File.ReadAllText(Path.Combine(folder.FullName, "ShiftWork.Mobile", "utils", "zones.ts")), "'([^']+)'\\.split").Groups[1].Value.Split(' ');

        Assert.True(zones.Length > 400, $"Only {zones.Length} zones read.");
        Assert.Empty(zones.Where(zone => !LineupTime.TryResolve(zone, out _)));
    }
}
