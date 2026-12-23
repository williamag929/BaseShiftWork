using ShiftWork.Api.Tests.TestHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services.Accounts;
using Xunit;

namespace ShiftWork.Api.Tests.Accounts;

public class AccountModelTests
{
    private const string Sql = "Host=none;Database=none";

    private static DbContextOptions<ShiftWorkContext> Options()
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>();
        options.UseLoqzenDatabase(Sql);
        return options.Options;
    }

    private static string[] Tables(ShiftWorkContext db) => db.Model.GetEntityTypes().Select(e => e.GetTableName()!).Distinct().Order().ToArray();

    [Fact]
    public void Model_HasNoIdentityRoleTables_AndNoDefaultNames()
    {
        using var db = new ShiftWorkContext(Options());
        var tables = Tables(db);
        Assert.DoesNotContain(tables, t => t.StartsWith("AspNet"));
        Assert.Contains("Accounts", tables);
        Assert.Contains("AccountAuthenticators", tables);
    }

    [Fact]
    public void Model_IsTheSameInToolsAndServer()
    {
        using var tools = new ShiftWorkContext(Options());
        var services = new ServiceCollection();
        services.AddDbContext<ShiftWorkContext>(o => o.UseLoqzenDatabase(Sql));
        services.AddLoqzenAccounts();
        using var server = services.BuildServiceProvider();
        var there = server.GetRequiredService<ShiftWorkContext>();
        Assert.Equal(Tables(tools), Tables(there));
        Assert.Equal(tools.Model.ToDebugString(MetadataDebugStringOptions.LongDefault), there.Model.ToDebugString(MetadataDebugStringOptions.LongDefault));
    }

    [Theory]
    [InlineData(typeof(Person))]
    [InlineData(typeof(CompanyUser))]
    public void SearchingByCompany_KeepsItsIndex(Type type)
    {
        using var db = new ShiftWorkContext(Options());
        Assert.Contains(db.Model.FindEntityType(type)!.GetIndexes(), i => i.Properties.Count == 1 && i.Properties[0].Name == "CompanyId");
    }

    [Fact]
    public async Task Audit_NeverStoresAHash()
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).AddInterceptors(new AuditInterceptor(new HttpContextAccessor())).Options;
        await using var db = new ShiftWorkContext(options);
        db.Invitations.Add(new Invitation { InvitationId = Guid.NewGuid(), CompanyId = "A", PersonId = 1, Email = "ana@x.com", Hash = "SECRET-HASH" });
        await db.SaveChangesAsync();
        Assert.NotEmpty(db.AuditHistories);
        Assert.DoesNotContain("SECRET-HASH", System.Text.Json.JsonSerializer.Serialize(db.AuditHistories.ToList()));
    }
}
