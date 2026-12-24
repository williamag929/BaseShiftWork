using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.People;

/// <summary>The number payroll knows a person by: kept as typed, one per person in a company.</summary>
public class EmployeeNumberTests
{
    private readonly string _database = Guid.NewGuid().ToString();

    public EmployeeNumberTests()
    {
        using var db = Context();
        db.Persons.Add(new Person { PersonId = 5, CompanyId = "A", Name = "Ana", Email = "ana@x.com", Status = "Active", EmployeeNumber = "00123", ExternalCode = "proc-1" });
        db.Persons.Add(new Person { PersonId = 6, CompanyId = "A", Name = "Bo", Email = "bo@x.com", Status = "Inactive", EmployeeNumber = "AB-7" });
        db.Persons.Add(new Person { PersonId = 8, CompanyId = "B", Name = "Cy", Email = "cy@x.com", Status = "Active" });
        db.SaveChanges();
    }

    private ShiftWorkContext Context() => new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database).Options);
    private static PeopleService People(ShiftWorkContext db) => new(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object);
    private static Person New(string? number, string company = "A") =>
        new() { CompanyId = company, Name = "New", Email = $"{Guid.NewGuid():N}@x.com", Status = "Active", EmployeeNumber = number };

    private Person Edit(int id, string? number) => new()
    {
        PersonId = id, CompanyId = "A", Name = "Ana", Email = "ana@x.com", Status = "Active", EmployeeNumber = number,
    };

    [Theory]
    [InlineData(" 00200 ", "00200")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public async Task ItIsKeptTrimmed_WithItsLeadingZeros_AndIsNotRequired(string? typed, string? kept)
    {
        await using var db = Context();

        var person = await People(db).Add(New(typed));

        Assert.Equal(kept, person.EmployeeNumber);
        Assert.Null(person.ExternalCode);
    }

    [Theory]
    [InlineData("00123")]
    [InlineData(" ab-7 ")]
    public async Task ARepeatedOne_IsRefusedWhateverItsCaseAndEvenFromSomebodyInactive(string typed)
    {
        await using var db = Context();

        var refused = await Assert.ThrowsAsync<RecordRefusedException>(() => People(db).Add(New(typed)));

        Assert.Equal(("person_employee_number_taken", true), (refused.Code, refused.Conflict));
    }

    [Fact]
    public async Task AnotherCompanyMayUseTheSameOne()
    {
        await using var db = Context();
        Assert.Equal("00123", (await People(db).Add(New("00123", "B"))).EmployeeNumber);
    }

    [Theory]
    [InlineData("=1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@a")]
    [InlineData("1\n2")]
    [InlineData("123456789012345678901234567890123")]
    public async Task WhatASpreadsheetWouldChangeOrThatDoesNotFit_IsRefused(string typed)
    {
        await using var db = Context();

        var refused = await Assert.ThrowsAsync<RecordRefusedException>(() => People(db).Add(New(typed)));

        Assert.Equal("person_employee_number_invalid", refused.Code);
    }

    [Fact]
    public async Task AnEditThatDoesNotSendIt_KeepsIt_AndAnEmptyOneClearsIt()
    {
        await using (var db = Context()) await People(db).Update(Edit(5, null));
        await using (var db = Context()) Assert.Equal("00123", db.Persons.Single(p => p.PersonId == 5).EmployeeNumber);
        await using (var db = Context()) await People(db).Update(Edit(5, ""));
        await using (var db = Context()) Assert.Null(db.Persons.Single(p => p.PersonId == 5).EmployeeNumber);
    }

    [Fact]
    public async Task AnEditToSomebodyElsesNumber_IsRefused()
    {
        await using var db = Context();
        await Assert.ThrowsAsync<RecordRefusedException>(() => People(db).Update(Edit(5, "ab-7")));
    }

    [PostgresFact]
    public async Task TheDatabaseHoldsOnePerCompanyToo()
    {
        await using var db = Context();
        db.Persons.Add(New("x1"));
        db.Persons.Add(New("X1"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
