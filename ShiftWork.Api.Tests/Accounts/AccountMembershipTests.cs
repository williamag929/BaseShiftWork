using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

public class AccountMembershipTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    private readonly Guid _ana;

    public AccountMembershipTests()
    {
        _ana = _w.Account("ana@x.com").Id;
        SecondStep(true);
        _w.Person(1, "A", "ana@x.com", account: _ana);
        _w.User("a", "A", "ana@x.com", Admin, _ana, person: 1);
        _w.Person(2, "B", "ana@x.com", account: _ana);
        _w.User("b", "B", "ana@x.com", EmployeeB, _ana, person: 2);
    }

    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task TheListOfCompanies_HoldsOnlyTheirOwn()
    {
        _w.Db.Companies.Add(new Company { CompanyId = "Z", Name = "Somebody else", Email = "z@z.com", Address = "", PhoneNumber = "", TimeZone = "UTC" });
        await _w.Db.SaveChangesAsync();
        var list = typeof(Api.Controllers.CompanyController).GetMethods().Single(m => m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpGetAttribute), false)
            .Cast<Microsoft.AspNetCore.Mvc.HttpGetAttribute>().Any(a => string.IsNullOrEmpty(a.Template)));
        var controller = new Api.Controllers.CompanyController(new CompanyService(_w.Db, NullLogger<CompanyService>.Instance), NullLogger<Api.Controllers.CompanyController>.Instance, _w.Db)
        { ControllerContext = new() { HttpContext = new DefaultHttpContext { User = await _w.In(null, _ana) } } };
        var answer = await (Task<Microsoft.AspNetCore.Mvc.ActionResult<IEnumerable<Company>>>)list.Invoke(controller, null)!;
        var companies = Assert.IsAssignableFrom<IEnumerable<Company>>(((Microsoft.AspNetCore.Mvc.OkObjectResult)answer.Result!).Value);
        Assert.NotEmpty(companies);
        Assert.DoesNotContain(companies, c => c.CompanyId == "Z");
    }

    private void SecondStep(bool on)
    {
        _w.Db.Users.Single(u => u.Id == _ana).TwoFactorEnabled = on;
        _w.Db.SaveChanges();
    }

    private async Task<bool> Can(ClaimsPrincipal user, string company, string key)
    {
        var http = Http(company);
        http.User = user;
        var requirement = new PermissionRequirement(key);
        var context = new AuthorizationHandlerContext(new[] { requirement }, user, http);
        await ((IAuthorizationHandler)new PermissionAuthorizationHandler(_w.Db, new HttpContextAccessor { HttpContext = http })).HandleAsync(context);
        return context.HasSucceeded;
    }

    private async Task<bool> AnaCan(string company, string key) => await Can(await _w.In(company, _ana), company, key);

    [Fact]
    public async Task AdminInA_EmployeeInB_GetsEachCompanysRights()
    {
        Assert.True(await AnaCan("A", "roles.update"));
        Assert.True(await AnaCan("B", "people.read"));
        Assert.False(await AnaCan("B", "roles.update"));
        Assert.Equal(("1", "2"), ((await _w.In("A", _ana)).FindFirstValue("personId"), (await _w.In("B", _ana)).FindFirstValue("personId")));
    }

    [Fact]
    public async Task CompanyWithoutMembership_GivesNothing()
    {
        var stranger = _w.Account("luis@x.com").Id;
        Assert.False(await Can(await _w.In("A", stranger), "A", "people.read"));
        Assert.Null((await _w.In("A", stranger)).FindFirstValue(ClaimTypes.NameIdentifier));
    }

    [Fact]
    public async Task ChangedEmail_KeepsTheLink_AndTheSameEmailElsewhereGivesNothing()
    {
        _w.Db.CompanyUsers.Single(u => u.CompanyUserId == "a").Email = "new@x.com";
        _w.Db.CompanyUsers.Single(u => u.CompanyUserId == "b").AccountId = null;
        _w.Db.Persons.Single(p => p.PersonId == 2).AccountId = null;
        await _w.Db.SaveChangesAsync();
        Assert.True(await AnaCan("A", "roles.update"));
        Assert.False(await AnaCan("B", "people.read"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Blocked_OnEitherSide_GivesNothing(bool blockUser)
    {
        if (blockUser) _w.Db.CompanyUsers.Single(u => u.CompanyUserId == "a").IsActive = false;
        else _w.Db.Persons.Single(p => p.PersonId == 1).Status = "Inactive";
        await _w.Db.SaveChangesAsync();
        Assert.False(await AnaCan("A", "people.read"));
        Assert.Null((await _w.In("A", _ana)).FindFirstValue("personId"));
        Assert.True(await AnaCan("B", "people.read"));
        var me = (MeDto)(await _w.Accounts.MeAsync(_ana)).Body!;
        Assert.Equal(new[] { "B" }, me.Companies.Select(c => c.CompanyId));
        Assert.Equal(new[] { "B" }, (await new CompanyService(_w.Db, NullLogger<CompanyService>.Instance).GetCompaniesByAccountAsync(_ana)).Select(c => c.CompanyId));
    }

    [Fact]
    public async Task EmployeeWithoutUser_HasOnlyThePersonId()
    {
        var id = _w.Account("kiosk@x.com").Id;
        _w.Person(9, "A", "kiosk@x.com", account: id);
        var user = await _w.In("A", id);
        Assert.Equal(("9", "9"), (user.FindFirstValue("personId"), user.FindFirstValue(ClaimTypes.NameIdentifier)));
        Assert.False(await Can(user, "A", "people.read"));
        Assert.Equal(9, (await _w.Get<IActingPersonService>().ResolveAsync(user, "A")).PersonId);
    }

    [Fact]
    public async Task OtherSessions_AreLeftAlone()
    {
        var firebase = Firebase("uid-a");
        var transformation = new AccountClaimsTransformation(_w.Db, new HttpContextAccessor { HttpContext = Http("A") });
        Assert.Same(firebase, await transformation.TransformAsync(firebase));
        Assert.True(await Can(firebase, "A", "roles.update"));
        Assert.Null(UserClaims.AccountId(firebase));
    }

    [Fact]
    public async Task Blocking_EndsTheSessions_WhenNoCompanyIsLeft()
    {
        SecondStep(false); // the password is enough to sign in
        _w.User("marta", "A", "marta@x.com", AccountsWorld.Admin); // the last admin of a company can't be blocked
        await _w.SignIn("ana@x.com");
        var users = _w.Get<ICompanyUserService>();
        await users.SetActiveAsync("a", false);
        Assert.Null(_w.Db.AccountSessions.Single().EndedAt);
        await users.SetActiveAsync("b", false);
        Assert.NotNull(_w.Db.AccountSessions.Single().EndedAt);
    }

    [Fact]
    public async Task Me_ListsCompaniesWithRoles_AndAsksAdminsForASecondStep()
    {
        SecondStep(false);
        var me = (MeDto)(await _w.Accounts.MeAsync(_ana)).Body!;
        Assert.Equal(new[] { ("B", "Employee", (int?)2), ("A", "Admin", 1) }, me.Companies.Select(c => (c.CompanyId, c.Roles.Single(), c.PersonId)));
        Assert.True(me.SecondStepRequired);
        Assert.False(me.SecondStepOn);
    }
}
