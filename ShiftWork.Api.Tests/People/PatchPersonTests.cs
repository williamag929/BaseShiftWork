using ShiftWork.Api.Tests.TestHelpers;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.People;

public class PatchPersonTests
{
    private readonly ShiftWorkContext _db = new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);
    private readonly PeopleController _sut;

    public PatchPersonTests()
    {
        _db.Persons.Add(new Person { PersonId = 5, CompanyId = "A", Name = "Ana", Email = "ana@x.com", Pin = "pin-hash", PasswordHash = "old" });
        _db.SaveChanges();
        _sut = new PeopleController(
            new PeopleService(_db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object),
            new Mock<IShiftEventService>().Object, new Mock<ICompanyUserService>().Object, new Mock<ICompanyUserProfileService>().Object,
            new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper(), new MemoryCache(new MemoryCacheOptions()),
            NullLogger<PeopleController>.Instance, new Mock<IWebhookService>().Object,
            new Mock<IAuditLogService>().Object, _db, new RoleGrantRule(_db, new UserRoleService(_db, new Mock<IAuditLogService>().Object)),
            new Mock<ShiftWork.Api.Services.Accounts.IInvitationService>().Object);
    }

    [Theory]
    [InlineData("passwordHash")]
    [InlineData("pin")]
    [InlineData("companyId")]
    [InlineData("email")]
    [InlineData("status")]
    public async Task ProtectedField_IsRefused_AndNothingChanges(string field)
    {
        var result = await _sut.PatchPerson("A", 5, new Dictionary<string, object> { ["photoUrl"] = "new", [field] = "x" });
        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.False(_db.ChangeTracker.HasChanges());
        Assert.Equal(("old", "pin-hash", null), (_db.Persons.Single().PasswordHash, _db.Persons.Single().Pin, _db.Persons.Single().PhotoUrl));
    }

    [Fact]
    public async Task PhotoUrl_IsSaved()
    {
        Assert.IsType<OkObjectResult>((await _sut.PatchPerson("A", 5, new Dictionary<string, object> { ["photoUrl"] = "https://x/p.jpg" })).Result);
        Assert.Equal("https://x/p.jpg", _db.Persons.Single().PhotoUrl);
    }

    [Fact]
    public async Task EditingAPersonWithoutAPin_KeepsThePin()
    {
        await _sut.PutPerson("A", 5, new PersonDto { PersonId = 5, CompanyId = "A", Name = "Ana M", Email = "ana@x.com", Pin = "" });
        Assert.Equal(("Ana M", "pin-hash"), (_db.Persons.Single().Name, _db.Persons.Single().Pin));
    }
}
