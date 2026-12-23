using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

public class KioskPasswordAuditTests
{
    private static AuditHistory Change(string entity, string field) => new()
    {
        Id = Guid.NewGuid(), CompanyId = "c", EntityName = entity, EntityId = "1", ActionType = "Updated",
        ActionDate = new DateTime(2026, 5, 4, 12, 0, 0), UserId = "u1", UserName = "Olga",
        FieldName = field, OldValue = "old", NewValue = "new",
    };

    [Fact]
    public async Task TheMigration_BlanksOnlyTheStoredPasswordValues_AndKeepsEveryRow()
    {
        if (TestDatabase.Server == null) return;
        using var db = new ShiftWorkContext(new DbContextOptionsBuilder<ShiftWorkContext>()
            .UseTestDatabase(Guid.NewGuid().ToString()).Options);
        var password = Change("CompanySettings", "KioskAdminPasswordHash");
        var otherField = Change("CompanySettings", "DefaultTimeZone");
        var otherEntity = Change("Company", "KioskAdminPasswordHash");
        db.AuditHistories.AddRange(password, otherField, otherEntity);
        await db.SaveChangesAsync();

        var type = typeof(ShiftWorkContext).Assembly.GetTypes().Single(t => t.Name == "BlankKioskPasswordAudit");
        var migration = (Migration)Activator.CreateInstance(type)!;
        migration.ActiveProvider = db.Database.ProviderName!;
        foreach (var operation in migration.UpOperations.Cast<SqlOperation>())
            await db.Database.ExecuteSqlRawAsync(operation.Sql);
        db.ChangeTracker.Clear();

        var rows = await db.AuditHistories.ToDictionaryAsync(a => a.Id);
        Assert.Equal(3, rows.Count);
        var blanked = rows[password.Id];
        Assert.Equal((null, null, "Olga", password.ActionDate), (blanked.OldValue, blanked.NewValue, blanked.UserName, blanked.ActionDate));
        Assert.Equal("old", rows[otherField.Id].OldValue);
        Assert.Equal("new", rows[otherEntity.Id].NewValue);
    }
}
