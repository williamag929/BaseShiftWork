using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.CompanyUserProfiles;

public class AssignRoleToPersonTests
{
    // A deleted account leaves its user with no address; a person without one must not be taken for it.
    [Fact]
    public async Task SomebodyWithoutAnAddress_IsNotMatchedToAUserWithoutOne()
    {
        using var db = new ShiftWorkContext(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);
        db.Persons.Add(new Person { PersonId = 1, CompanyId = "A", Name = "Luis", Email = "", Status = "Active" });
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "gone", CompanyId = "A", Uid = "deleted_1", Email = "", DisplayName = "Ana" });
        db.SaveChanges();
        var profiles = new Mock<ICompanyUserProfileService>(MockBehavior.Strict);
        var controller = new CompanyUserProfilesController(profiles.Object, Mock.Of<IMapper>(), new MemoryCache(new MemoryCacheOptions()),
            NullLogger<CompanyUserProfilesController>.Instance, db);

        var result = await controller.AssignRoleToPerson("A", new AssignRoleToPersonRequest { PersonId = 1, RoleId = 2 });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }
}
