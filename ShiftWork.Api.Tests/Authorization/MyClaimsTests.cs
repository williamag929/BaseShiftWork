using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Authorization;

/// <summary>What the web is told it may do has to match what the permission check allows.</summary>
public class MyClaimsTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    private readonly CompanyUser _user = new() { CompanyUserId = "cu-1", Uid = "invited", Email = "pm@roofing.com", DisplayName = "PM", CompanyId = CompanyId };

    public MyClaimsTests()
    {
        var permission = new Permission { Key = "reports.approve", Name = "Approve reports" };
        var role = new Role { Name = "Manager", Description = "Manager", CompanyId = CompanyId };
        _w.Db.AddRange(_user, permission, role);
        _w.Db.SaveChanges();
        _w.Db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        _w.Db.UserRoles.Add(new UserRole { CompanyUserId = "cu-1", CompanyId = CompanyId, RoleId = role.RoleId });
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private async Task<ActionResult<UserClaimsDto>> Claims(string uid, string email, string verified)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, uid), new Claim(ClaimTypes.Email, email), new Claim("email_verified", verified) };
        var controller = new CompanyUsersController(new Mock<ICompanyUserService>().Object, new UserRoleService(_w.Db, new Mock<IAuditLogService>().Object),
            new Mock<ICompanyUserProfileService>().Object, NullLogger<CompanyUsersController>.Instance, new Mock<IMapper>().Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
        };
        return await controller.GetMyClaims(CompanyId);
    }

    private static List<string>? Keys(ActionResult<UserClaimsDto> result) => ((result.Result as OkObjectResult)?.Value as UserClaimsDto)?.Permissions?.ToList();

    [Fact]
    public async Task MatchesByUid() => Assert.Equal(new[] { "reports.approve" }, Keys(await Claims("invited", "x@x.com", "false")));

    [Fact]
    public async Task MatchesAnInvitedUserByVerifiedEmail() => Assert.Equal(new[] { "reports.approve" }, Keys(await Claims("new-uid", "pm@roofing.com", "true")));

    [Fact]
    public async Task UnverifiedEmail_IsNotFound() => Assert.IsType<NotFoundObjectResult>((await Claims("new-uid", "pm@roofing.com", "false")).Result);

    [Fact]
    public async Task InactiveUser_IsNotFound()
    {
        _user.IsActive = false;
        await _w.Db.SaveChangesAsync();
        Assert.IsType<NotFoundObjectResult>((await Claims("invited", "pm@roofing.com", "true")).Result);
    }
}
