using ShiftWork.Api.Tests.TestHelpers;
using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using Xunit;

namespace ShiftWork.Api.Tests.Authorization;

public class SessionIdentityTests : IDisposable
{
    private readonly ShiftWorkContext _db = new(new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(Guid.NewGuid().ToString()).Options);
    private readonly LoginAttempts _attempts = new(new MemoryCache(new MemoryCacheOptions()));
    private readonly IMapper _mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();

    public SessionIdentityTests()
    {
        _db.Persons.AddRange(
            new Person { PersonId = 5, CompanyId = "A", Name = "Ana", Email = "ana@x.com", Pin = "hash", PasswordHash = BCrypt.Net.BCrypt.HashPassword("correct1", 4) },
            new Person { PersonId = 6, CompanyId = "B", Name = "Boss", Email = "boss@x.com", PasswordHash = BCrypt.Net.BCrypt.HashPassword("bosspass", 4) });
        _db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-boss", Uid = "uid-boss", Email = "boss@x.com", CompanyId = "B", DisplayName = "Boss" });
        _db.Permissions.Add(new Permission { PermissionId = 1, Key = "people.read", Name = "p", Description = "", Status = "Active" });
        _db.Roles.Add(new Role { RoleId = 1, CompanyId = "B", Name = "Admin", Description = "" });
        _db.RolePermissions.Add(new RolePermission { RoleId = 1, PermissionId = 1 });
        _db.UserRoles.Add(new UserRole { CompanyUserId = "cu-boss", RoleId = 1, CompanyId = "B" });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private static ClaimsPrincipal Phone(int personId, string companyId, string email, string? uid = null) => User(
        ("iss", ApiToken.Issuer), (ClaimTypes.NameIdentifier, uid ?? personId.ToString()), (ClaimTypes.Email, email), ("companyId", companyId), ("personId", personId.ToString()));
    private static ClaimsPrincipal Firebase(string uid, string email, bool verified) => User(
        ("iss", "https://securetoken.google.com/p"), (ClaimTypes.NameIdentifier, uid), (ClaimTypes.Email, email), ("email_verified", verified ? "true" : "false"));
    private static ClaimsPrincipal User(params (string, string)[] claims) => new(new ClaimsIdentity(claims.Select(c => new Claim(c.Item1, c.Item2)), "test"));

    private async Task<bool> Can(ClaimsPrincipal user, string companyId)
    {
        var http = new DefaultHttpContext { User = user };
        http.Features.Set<IRouteValuesFeature>(new RouteValuesFeature { RouteValues = new RouteValueDictionary { ["companyId"] = companyId } });
        var requirement = new PermissionRequirement("people.read");
        var context = new AuthorizationHandlerContext(new[] { requirement }, user, http);
        await ((IAuthorizationHandler)new PermissionAuthorizationHandler(_db, new HttpContextAccessor { HttpContext = http })).HandleAsync(context);
        return context.HasSucceeded;
    }

    private AuthController Auth(ClaimsPrincipal? user = null) => new(
        _db, _mapper, NullLogger<AuthController>.Instance, new ConfigurationBuilder().Build(),
        new Mock<INotificationService>().Object, new Mock<ICompanyRegistrationService>().Object, new Mock<IAccountSessionService>().Object)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user ?? new ClaimsPrincipal(), RequestServices = new ServiceCollection().AddSingleton(_attempts).BuildServiceProvider() },
        },
    };

    [Fact]
    public async Task Uid_GivesTheRole() => Assert.True(await Can(Firebase("uid-boss", "boss@x.com", false), "B"));

    [Fact]
    public async Task UnverifiedEmail_GivesNothing()
    {
        Assert.False(await Can(Firebase("someone-else", "boss@x.com", false), "B"));
        Assert.True(await Can(Firebase("someone-else", "boss@x.com", true), "B"));
    }

    [Fact]
    public async Task PhoneSessionOfOneCompany_GivesNothingInAnother()
    {
        // An admin of company A can type boss@x.com on an employee of A.
        Assert.False(await Can(Phone(9, "A", "boss@x.com"), "B"));
        Assert.True(await Can(Phone(6, "B", "boss@x.com"), "B"));
    }

    [Fact]
    public async Task InactiveUser_IsDenied()
    {
        _db.CompanyUsers.Single().IsActive = false;
        await _db.SaveChangesAsync();
        Assert.False(await Can(Firebase("uid-boss", "boss@x.com", true), "B"));
        Assert.IsType<UnauthorizedObjectResult>(await Auth().Login(new ApiLoginRequest("boss@x.com", "bosspass")));
    }

    [Fact]
    public async Task SetPassword_OnlyOwn()
    {
        var before = _db.Persons.Single(p => p.PersonId == 6).PasswordHash;
        var refused = Assert.IsType<ObjectResult>(await Auth(Phone(5, "A", "ana@x.com")).SetPassword(new SetPasswordRequest(6, "stolen99")));
        Assert.Equal(403, refused.StatusCode);
        Assert.Equal(before, _db.Persons.Single(p => p.PersonId == 6).PasswordHash);

        Assert.IsType<OkObjectResult>(await Auth(Phone(5, "A", "ana@x.com")).SetPassword(new SetPasswordRequest(5, "brandnew1")));
    }

    [Fact]
    public async Task SyncPassword_NeedsAVerifiedEmail()
    {
        Assert.Equal(403, Assert.IsType<ObjectResult>(await Auth(Firebase("x", "boss@x.com", false)).SyncPassword(new SyncPasswordRequest("stolen99"))).StatusCode);
        Assert.IsType<OkObjectResult>(await Auth(Firebase("x", "boss@x.com", true)).SyncPassword(new SyncPasswordRequest("brandnew1")));
    }

    [Fact]
    public async Task Login_BlocksAfterTooManyFailures()
    {
        for (var i = 0; i < LoginAttempts.Limit; i++)
            Assert.IsType<UnauthorizedObjectResult>(await Auth().Login(new ApiLoginRequest("ana@x.com", "wrong")));
        Assert.Equal(429, Assert.IsType<ObjectResult>(await Auth().Login(new ApiLoginRequest("ANA@x.com", "correct1"))).StatusCode);
        Assert.IsType<OkObjectResult>(await Auth().Login(new ApiLoginRequest("boss@x.com", "bosspass")));
    }

    [Fact]
    public async Task Login_InactivePerson_IsRefused()
    {
        _db.Persons.Single(p => p.PersonId == 5).Status = "Inactive";
        await _db.SaveChangesAsync();
        Assert.IsType<UnauthorizedObjectResult>(await Auth().Login(new ApiLoginRequest("ana@x.com", "correct1")));
    }

    [Fact]
    public async Task Invite_ExpiresAfterSevenDays()
    {
        var invited = new CompanyUser { CompanyUserId = "cu-ana", Uid = "invite_1", Email = "ana@x.com", CompanyId = "A", DisplayName = "Ana", UpdatedAt = DateTime.UtcNow.AddDays(-8) };
        _db.CompanyUsers.Add(invited);
        await _db.SaveChangesAsync();
        var request = new AcceptInviteRequest("invite_1", "A", 5, "ana@x.com", "brandnew1");
        Assert.IsType<NotFoundObjectResult>(await Auth().AcceptInvite(request));

        invited.UpdatedAt = DateTime.UtcNow.AddDays(-6);
        await _db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await Auth().AcceptInvite(request));
        Assert.IsType<NotFoundObjectResult>(await Auth().AcceptInvite(request));
    }

    [Fact]
    public void Responses_NeverCarryPinOrPassword()
    {
        var person = _db.Persons.Single(p => p.PersonId == 5);
        Assert.Null(_mapper.Map<PersonDto>(person).Pin);
        var json = System.Text.Json.JsonSerializer.Serialize(new Person { Pin = "secret-pin", PasswordHash = "secret-hash" });
        Assert.DoesNotContain("secret-", json);
    }

    [Fact]
    public void BodyCompany_IsReplacedByTheRoute()
    {
        var http = new DefaultHttpContext();
        http.Features.Set<IRouteValuesFeature>(new RouteValuesFeature { RouteValues = new RouteValueDictionary { ["companyId"] = "A" } });
        var dto = new PersonDto { CompanyId = "B" };
        var context = new ActionExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>(),
            new Dictionary<string, object?> { ["companyId"] = "A", ["personDto"] = dto, ["nothing"] = null }, new object());
        new RouteCompanyFilter().OnActionExecuting(context);
        Assert.Equal("A", dto.CompanyId);
    }
}
