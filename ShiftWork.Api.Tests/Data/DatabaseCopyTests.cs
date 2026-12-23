using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Tests.TestHelpers;
using ShiftWork.DataCopy;
using Xunit;

namespace ShiftWork.Api.Tests.Data;

/// <summary>The old database is played by another PostgreSQL. Without TEST_POSTGRES only the values are tested.</summary>
public class DatabaseCopyTests
{
    private static async Task<ShiftWorkContext> OldAsync()
    {
        var old = new ShiftWorkContext(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);
        old.Companies.Add(new Company { CompanyId = "c1", Name = "Techos", Email = "o@x.com", PhoneNumber = "1", Address = "a", TimeZone = "America/New_York" });
        old.Persons.Add(new Person { PersonId = 7, CompanyId = "c1", Name = "Ana Ruíz", Email = "ana@x.com  ", Status = "Active" });
        old.ShiftEvents.AddRange(Punch("clockin", 11), Punch("clockout", 19));
        await old.SaveChangesAsync();
        return old;
    }

    private static ShiftEvent Punch(string type, int hour) => new()
    { EventLogId = Guid.NewGuid(), CompanyId = "c1", PersonId = 7, EventType = type, EventDate = new DateTime(2026, 12, 14, hour, 0, 0, DateTimeKind.Utc) };

    [Fact]
    public async Task EverythingArrives_AndNewRowsGoOnFromTheLastNumber()
    {
        if (TestDatabase.Server == null) return;
        await using var old = await OldAsync();
        await using var fresh = TestDatabase.Empty();
        var log = new StringWriter();

        await DatabaseCopy.RunAsync(old, fresh, log);

        fresh.ChangeTracker.Clear();
        var ana = await fresh.Persons.SingleAsync();
        Assert.Equal((7, "Ana Ruíz", "ana@x.com"), (ana.PersonId, ana.Name, ana.Email));
        Assert.Equal(new DateTime(2026, 12, 14, 11, 0, 0), await fresh.ShiftEvents.MinAsync(e => e.EventDate));
        Assert.Contains("7.50 of 1 people", log.ToString());

        var next = new Person { CompanyId = "c1", Name = "Luis", Email = "luis@x.com", Status = "Active" };
        fresh.Persons.Add(next);
        await fresh.SaveChangesAsync();
        Assert.Equal(8, next.PersonId);
        // Counting the hours must not create the settings that the company does not have.
        Assert.False(await old.CompanySettings.AnyAsync());
    }

    [Fact]
    public async Task ADatabaseInUse_IsNotTouched()
    {
        if (TestDatabase.Server == null) return;
        await using var old = await OldAsync();
        await using var fresh = TestDatabase.Empty();
        await fresh.Database.MigrateAsync();
        fresh.Permissions.Add(new Permission { Key = "people.read", Name = "x", Status = "Active" });
        await fresh.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<CopyException>(() => DatabaseCopy.RunAsync(old, fresh, TextWriter.Null));

        Assert.Contains("Permissions", error.Message);
        Assert.False(await fresh.Persons.AnyAsync());
    }

    [Fact]
    public async Task ARowThatPointsAtNothing_StopsTheCopy()
    {
        if (TestDatabase.Server == null) return;
        await using var old = await OldAsync();
        old.UserRoles.Add(new UserRole { CompanyUserId = "nobody", RoleId = 99, CompanyId = "c1" });
        await old.SaveChangesAsync();
        await using var fresh = TestDatabase.Empty();

        var error = await Assert.ThrowsAsync<CopyException>(() => DatabaseCopy.RunAsync(old, fresh, TextWriter.Null));

        Assert.Contains("UserRoles", error.Message);
        fresh.ChangeTracker.Clear();
        await fresh.Database.CloseConnectionAsync();
        Assert.False(await fresh.Persons.AnyAsync());
    }

    [Fact]
    public void Values_LoseOnlyWhatPostgresCannotKeep()
    {
        Assert.Equal(" ana", Values.Convert(" an\0a  ", "text"));
        // The company of a kiosk question was a number and is text now.
        Assert.Equal("5", Values.Convert(5, "text"));
        Assert.Equal(5, Values.Convert(5, "integer"));
        Assert.Null(Values.Convert(DBNull.Value, "text"));
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5).AddTicks(1234560), Values.Convert(new DateTime(2026, 1, 2, 3, 4, 5).AddTicks(1234567), "timestamp without time zone"));
        Assert.Equal(new DateOnly(2026, 1, 2), Values.Convert(new DateTime(2026, 1, 2), "date"));
        Assert.Equal(new DateTime(2026, 1, 2, 8, 0, 0, DateTimeKind.Utc), Values.Convert(new DateTimeOffset(2026, 1, 2, 3, 0, 0, TimeSpan.FromHours(-5)), "timestamp with time zone"));
        Assert.Equal(TimeSpan.FromHours(7), Values.Convert(TimeSpan.FromHours(7), "interval"));
    }

    [Fact]
    public void Hash_IsTheSameForTheSameValue_AndNotForNeighbours()
    {
        Assert.Equal(Values.Hash(new object?[] { 1.50m }), Values.Hash(new object?[] { 1.5m }));
        Assert.NotEqual(Values.Hash(new object?[] { "a", "bc" }), Values.Hash(new object?[] { "ab", "c" }));
        Assert.NotEqual(Values.Hash(new object?[] { null }), Values.Hash(new object?[] { "-" }));
    }
}
