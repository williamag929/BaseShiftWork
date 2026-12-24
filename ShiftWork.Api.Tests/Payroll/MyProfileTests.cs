using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Payroll;

/// <summary>A person changes their own name, phone and language, and nothing else of their record.</summary>
public class MyProfileTests : IDisposable
{
    private const int Ana = 5, Bo = 6;
    private readonly WorkedTimeWorld _w = new();

    public MyProfileTests()
    {
        _w.Person(Ana, "Ana", email: "ana@x.com");
        _w.Person(Bo, "Bo", email: "bo@x.com");
        var ana = _w.Db.Persons.Local.Single(p => p.PersonId == Ana);
        (ana.Address, ana.ExternalCode, ana.EmployeeNumber, ana.PhoneNumber, ana.PtoStartingBalance) = ("1 Elm", "PC-7", "00042", "555 0100 200", 40m);
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private MyProfileController Signed(string email) => new(new MyProfileService(_w.Db), new ActingPersonService(_w.Db), new MemoryCache(new MemoryCacheOptions()))
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Email, email), new Claim("email_verified", "true") }, "test")) },
        },
    };

    private static MyProfileDto Read(IActionResult result) => (MyProfileDto)Assert.IsType<OkObjectResult>(result).Value!;

    [Fact]
    public async Task ChangesOnlyWhatWasSent_OfOnesOwnRecord()
    {
        var saved = Read(await Signed("ana@x.com").Patch(CompanyId, new MyProfileChangesDto { Name = " Ana Ruiz ", PhoneNumber = "555 0100 999" }));

        Assert.Equal(("Ana Ruiz", "555 0100 999", "ana@x.com", "00042"), (saved.Name, saved.PhoneNumber, saved.Email, saved.EmployeeNumber));
        await using var db = _w.NewContext();
        var ana = db.Persons.Single(p => p.PersonId == Ana);
        Assert.Equal(("1 Elm", "PC-7", "00042", 40m, "ana@x.com"), (ana.Address, ana.ExternalCode, ana.EmployeeNumber, ana.PtoStartingBalance, ana.Email));
        Assert.Equal("Bo", db.Persons.Single(p => p.PersonId == Bo).Name);
    }

    [Fact]
    public async Task KeepsTheLanguage_WithoutTouchingTheRest()
    {
        await Signed("ana@x.com").Patch(CompanyId, new MyProfileChangesDto { PreferredLanguage = "es" });

        var mine = Read(await Signed("ana@x.com").Get(CompanyId));
        Assert.Equal(("Ana", "555 0100 200", "es"), (mine.Name, mine.PhoneNumber, mine.PreferredLanguage));
    }

    [Fact]
    public async Task ANameCannotBeEmptied_AndAPhoneCan()
    {
        var refused = await Signed("ana@x.com").Patch(CompanyId, new MyProfileChangesDto { Name = "  " });
        var cleared = Read(await Signed("ana@x.com").Patch(CompanyId, new MyProfileChangesDto { PhoneNumber = "" }));

        Assert.IsType<BadRequestObjectResult>(refused);
        Assert.Equal(("Ana", null), (cleared.Name, cleared.PhoneNumber));
    }

    [Fact]
    public async Task SomebodyWhoIsNotAPersonOfTheCompanyGetsNothing()
    {
        Assert.IsType<NotFoundResult>(await Signed("other@x.com").Get(CompanyId));
        Assert.IsType<NotFoundResult>(await Signed("other@x.com").Patch(CompanyId, new MyProfileChangesDto { Name = "X" }));
    }
}
