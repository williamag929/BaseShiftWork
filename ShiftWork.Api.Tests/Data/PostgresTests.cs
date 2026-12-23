using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Data;

/// <summary>What only a real database can answer. Without TEST_POSTGRES these do nothing.</summary>
public class PostgresTests
{
    private static ShiftWorkContext NewDatabase() =>
        new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);

    private static Person Ana(string email = "Ana.Ruiz@x.com") => new() { CompanyId = "c1", Name = "Ana Ruíz", Email = email, Status = "Active" };

    [Fact]
    public async Task Text_IsComparedWithoutUpperOrLowerCase_ButWithAccents()
    {
        if (TestDatabase.Server == null) return;
        await using var db = NewDatabase();
        db.Persons.Add(Ana());
        await db.SaveChangesAsync();

        Assert.True(await db.Persons.AnyAsync(p => p.Email == "ana.ruiz@X.COM" && p.Status == "active"));
        Assert.True(await db.Persons.AnyAsync(p => p.Name.Contains("ruíz") && p.Name.StartsWith("ana")));
        Assert.True(await db.Persons.AnyAsync(p => new[] { "ACTIVE" }.Contains(p.Status)));
        Assert.False(await db.Persons.AnyAsync(p => p.Name.Contains("ruiz")));
    }

    [Fact]
    public async Task TheSameEmail_IsOneAccount_WhateverItsCase()
    {
        if (TestDatabase.Server == null) return;
        await using var db = NewDatabase();
        db.Users.Add(new Account { Id = Guid.NewGuid(), DisplayName = "A", Email = "a@x.com", NormalizedEmail = "A@X.COM" });
        await db.SaveChangesAsync();
        db.Users.Add(new Account { Id = Guid.NewGuid(), DisplayName = "B", Email = "a@x.com", NormalizedEmail = "a@x.com" });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }

    [Fact]
    public async Task Dates_KeepTheirDigits_WhateverTheirKind()
    {
        if (TestDatabase.Server == null) return;
        var seven = new DateTime(2027, 7, 5, 7, 0, 0);
        await using var db = NewDatabase();
        foreach (var kind in new[] { DateTimeKind.Utc, DateTimeKind.Unspecified })
            db.Schedules.Add(new Schedule { Name = "s", CompanyId = "c1", PersonId = "1", Status = "published", StartDate = DateTime.SpecifyKind(seven, kind), EndDate = DateTime.SpecifyKind(seven, kind) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(new[] { seven, seven }, await db.Schedules.Where(s => s.StartDate == DateTime.SpecifyKind(seven, DateTimeKind.Utc)).Select(s => s.StartDate).ToArrayAsync());
    }

    [Fact]
    public void TheMigrations_MatchTheModel()
    {
        if (TestDatabase.Server == null) return;
        using var db = NewDatabase();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(db.Database.GetPendingMigrations());
    }

    [Fact]
    public void TheDatabase_GivesTheIds()
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>();
        options.UseLoqzenDatabase("Host=none;Database=none");
        using var db = new ShiftWorkContext(options.Options);
        Assert.Equal(Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn,
            NpgsqlPropertyExtensions.GetValueGenerationStrategy(db.Model.FindEntityType(typeof(Person))!.FindProperty(nameof(Person.PersonId))!));
    }

    [Fact]
    public void TextFromClients_LosesTheCharacterPostgresRefuses()
    {
        var options = new System.Text.Json.JsonSerializerOptions { Converters = { new ShiftWork.Api.Helpers.CleanTextJsonConverter() } };
        Assert.Equal("ana", System.Text.Json.JsonSerializer.Deserialize<string>("\"a\\u0000na\"", options));
        var pairs = new Dictionary<string, string> { ["k"] = "v" };
        Assert.Equal(pairs, System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>("{\"k\":\"v\"}", options));
        Assert.Equal("{\"k\":\"v\"}", System.Text.Json.JsonSerializer.Serialize(pairs, options));
    }

    [Theory]
    [InlineData("Server=x;Initial Catalog=y;User Id=z")]
    [InlineData("Server=x,1433;Database=y;User Id=z;Password=w")]
    public void ASqlServerAddress_IsRefusedWithAClearMessage(string connectionString) =>
        Assert.Contains("PostgreSQL", Assert.Throws<InvalidOperationException>(() => new DbContextOptionsBuilder<ShiftWorkContext>().UseLoqzenDatabase(connectionString)).Message);
}
