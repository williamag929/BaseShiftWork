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

public class DuplicatePersonTests
{
    private readonly ShiftWorkContext _db = new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);
    private readonly PeopleController _sut;

    public DuplicatePersonTests()
    {
        _db.Persons.Add(new Person { PersonId = 5, CompanyId = "A", Name = "Ana", Email = "Ana@x.com", PhoneNumber = "+1 (305) 555-0101" });
        _db.SaveChanges();
        _sut = new PeopleController(
            new PeopleService(_db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object),
            new Mock<IShiftEventService>().Object, new Mock<ICompanyUserService>().Object, new Mock<ICompanyUserProfileService>().Object,
            new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper(), new MemoryCache(new MemoryCacheOptions()),
            NullLogger<PeopleController>.Instance, new Mock<IWebhookService>().Object,
            new Mock<IAuditLogService>().Object, _db, new RoleGrantRule(_db, new UserRoleService(_db, new Mock<IAuditLogService>().Object)),
            new Mock<ShiftWork.Api.Services.Accounts.IInvitationService>().Object);
    }

    private async Task<IActionResult?> Post(string company, string email, string? phone) =>
        (await _sut.PostPerson(company, new PersonDto { CompanyId = company, Name = "New", Email = email, PhoneNumber = phone, Status = "Active" })).Result;

    [Theory]
    [InlineData(" ana@X.com ", null, "person_email_taken")]
    [InlineData("other@x.com", "305.555.0101", "person_phone_taken")]
    public async Task SameEmailOrPhone_IsRefused(string email, string? phone, string code)
    {
        var refused = Assert.IsType<ConflictObjectResult>(await Post("A", email, phone));
        Assert.Contains(code, refused.Value!.ToString());
        Assert.Equal(1, _db.Persons.Count());
    }

    [Fact]
    public async Task ASharedPhone_IsSavedWhenAskedFor_AndATakenEmailStillIsNot()
    {
        PersonDto New(string email) => new() { CompanyId = "A", Name = "Luis", Email = email, PhoneNumber = "305 555 0101", Status = "Active" };
        Assert.IsType<CreatedAtActionResult>((await _sut.PostPerson("A", New("luis@x.com"), allowSharedPhone: true)).Result);
        var refused = Assert.IsType<ConflictObjectResult>((await _sut.PostPerson("A", New("ana@x.com"), allowSharedPhone: true)).Result);
        Assert.Contains("person_email_taken", refused.Value!.ToString());
        Assert.Equal(2, _db.Persons.Count());
    }

    [Theory]
    [InlineData("B", "ana@x.com", "305 555 0101")] // another company
    [InlineData("A", "other@x.com", "305 555 0199")]
    [InlineData("A", "", null)]
    [InlineData("A", "", "0101")] // too short to tell people apart
    public async Task Others_AreSaved(string company, string email, string? phone)
    {
        Assert.IsType<CreatedAtActionResult>(await Post(company, email, phone));
    }
}
