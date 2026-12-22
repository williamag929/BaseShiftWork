using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

/// <summary>An Admin's password alone opens nothing of the company.</summary>
public class SecondStepRequiredTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    private readonly Guid _ana, _luis;

    public SecondStepRequiredTests()
    {
        _ana = _w.Account("ana@x.com").Id;
        _luis = _w.Account("luis@x.com").Id;
        _w.Person(1, "A", "ana@x.com", account: _ana);
        _w.User("a", "A", "ana@x.com", Admin, _ana, person: 1);
        _w.User("b", "B", "ana@x.com", EmployeeB, _ana);
        _w.User("l", "A", "luis@x.com", Employee, _luis);
    }

    public void Dispose() => _w.Dispose();

    private void SecondStep(bool on)
    {
        _w.Db.Users.Single(u => u.Id == _ana).TwoFactorEnabled = on;
        _w.Db.SaveChanges();
    }

    /// <summary>What a request gets, and whether it reached the route.</summary>
    private static async Task<(int Status, bool Reached, string Body)> Ask(ClaimsPrincipal user)
    {
        var http = new DefaultHttpContext { User = user };
        http.Response.Body = new MemoryStream();
        var reached = false;
        await new SecondStepRequired(_ => { reached = true; return Task.CompletedTask; }).InvokeAsync(http);
        http.Response.Body.Position = 0;
        return (http.Response.StatusCode, reached, await new StreamReader(http.Response.Body).ReadToEndAsync());
    }

    [Fact]
    public async Task AdminWithoutIt_IsStopped_AndCarriesNoRights()
    {
        var user = await _w.In("A", _ana);
        Assert.Equal((403, false, "{\"code\":\"second_step_required\"}"), await Ask(user));
        Assert.Null(user.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Null(user.FindFirstValue("personId"));
    }

    [Fact]
    public async Task TurningItOnAndOff_AppliesAtOnce()
    {
        SecondStep(true);
        Assert.True((await Ask(await _w.In("A", _ana))).Reached);
        SecondStep(false);
        Assert.False((await Ask(await _w.In("A", _ana))).Reached);
    }

    [Fact]
    public async Task EmployeeWithoutIt_Passes() => Assert.True((await Ask(await _w.In("A", _luis))).Reached);

    [Fact]
    public async Task AdminInOneCompany_PassesInTheOther_AndInRoutesWithoutACompany()
    {
        Assert.True((await Ask(await _w.In("B", _ana))).Reached);
        Assert.True((await Ask(await _w.In(null, _ana))).Reached);
    }

    [Fact]
    public async Task BecomingAdmin_AppliesAtOnce()
    {
        _w.Db.UserRoles.Add(new Api.Models.UserRole { CompanyUserId = "l", CompanyId = "A", RoleId = Admin });
        await _w.Db.SaveChangesAsync();
        Assert.False((await Ask(await _w.In("A", _luis))).Reached);
    }

    [Fact]
    public async Task OlderLogins_AreNotAffected() => Assert.True((await Ask(Firebase("uid-a"))).Reached);

    [Fact]
    public void OnboardingStatus_NeedsARightInThatCompany()
    {
        var action = typeof(CompanyController).GetMethod(nameof(CompanyController.PatchOnboardingStatus))!;
        Assert.Contains(action.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>(), a => a.Policy == "company-settings.update");
    }
}
