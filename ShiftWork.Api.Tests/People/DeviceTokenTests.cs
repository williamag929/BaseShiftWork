using ShiftWork.Api.Tests.TestHelpers;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using Xunit;

namespace ShiftWork.Api.Tests.People;

public class DeviceTokenTests
{
    [Fact]
    public async Task APhone_NotifiesOnlyWhoeverUsedItLast()
    {
        await using var db = new ShiftWorkContext(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(nameof(APhone_NotifiesOnlyWhoeverUsedItLast)).Options);
        var controller = new DeviceTokensController(db);
        Task Register(string company, int person, string token) =>
            controller.RegisterDeviceToken(company, person, new DeviceTokenDto { DeviceToken = token, Platform = "android" });

        await Register("A", 1, "shared");
        await Register("A", 1, "own");
        await Register("A", 2, "shared");
        await Register("B", 22, "shared");
        await Register("B", 22, "shared");

        var rows = await db.DeviceTokens.OrderBy(t => t.PersonId).Select(t => $"{t.CompanyId} {t.PersonId} {t.Token}").ToListAsync();
        Assert.Equal(new[] { "A 1 own", "B 22 shared" }, rows);
    }
}
