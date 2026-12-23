using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using AutoMapper;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Authorization;

public class ActingPersonServiceTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();

    public ActingPersonServiceTests()
    {
        _w.Person(5, "Ana", email: "Ana@Roofing.com");
        _w.Person(50, "Other", companyId: "88", email: "other@x.com");
        _w.Db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-1", Uid = "uid-1", Email = "admin@roofing.com", DisplayName = "Admin", CompanyId = CompanyId });
        _w.Db.CompanyUsers.Add(new CompanyUser { CompanyUserId = "cu-2", Uid = "uid-2", Email = "ana@roofing.com", DisplayName = "Ana", CompanyId = CompanyId });
        _w.Db.SaveChanges();
    }

    public void Dispose() => _w.Dispose();

    private static ClaimsPrincipal User(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "test"));

    private Task<ActingPerson> Resolve(params (string, string)[] claims) =>
        new ActingPersonService(_w.Db).ResolveAsync(User(claims), CompanyId);

    [Fact]
    public async Task UsesPersonIdClaim() => Assert.Equal(5, (await Resolve(("personId", "5"))).PersonId);

    [Fact]
    public async Task IgnoresPersonIdFromAnotherCompany()
    {
        var actor = await Resolve(("personId", "50"), (ClaimTypes.Email, "other@x.com"));
        Assert.Equal(new ActingPerson(null, null), actor);
    }

    [Fact]
    public async Task MatchesWebUserByEmail()
    {
        var actor = await Resolve((ClaimTypes.NameIdentifier, "uid-2"), (ClaimTypes.Email, "ANA@roofing.com"), ("email_verified", "true"));
        Assert.Equal(new ActingPerson(5, "cu-2"), actor);
    }

    [Fact]
    public async Task UnverifiedEmail_MatchesNobody() =>
        Assert.False((await Resolve((ClaimTypes.NameIdentifier, "stranger"), (ClaimTypes.Email, "ana@roofing.com"), ("email_verified", "false"))).IsKnown);

    [Fact]
    public async Task PhoneSessionOfAnotherCompany_MatchesNobody() =>
        Assert.False((await Resolve(("iss", ApiToken.Issuer), ("companyId", "88"), ("personId", "50"), (ClaimTypes.Email, "ana@roofing.com"))).IsKnown);

    [Fact]
    public async Task WebAdminWithoutPerson_ReturnsCompanyUserOnly()
    {
        var actor = await Resolve((ClaimTypes.NameIdentifier, "uid-1"), (ClaimTypes.Email, "admin@roofing.com"));
        Assert.Equal(new ActingPerson(null, "cu-1"), actor);
        Assert.True(actor.IsKnown);
    }

    [Fact]
    public async Task UnknownUser_ReturnsBothNull()
    {
        var actor = await Resolve((ClaimTypes.NameIdentifier, "nobody"), (ClaimTypes.Email, "nobody@x.com"));
        Assert.False(actor.IsKnown);
    }

    private T As<T>(T controller, params (string, string)[] claims) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = User(claims) } };
        return controller;
    }

    private ShiftSummaryApprovalsController Approvals() => new(new ShiftSummaryApprovalService(_w.Db, _w.Service(), _w.Clock, new OwnHoursService(_w.Db, _w.Summaries())), new ActingPersonService(_w.Db));

    private TimeOffRequestsController TimeOff() => new(
        _w.Db, NullLogger<TimeOffRequestsController>.Instance, new Mock<IMapper>().Object, new Mock<IPeopleService>().Object,
        FakePush.Create(_w.Db),
        new TimeOffDecisionService(_w.Db, new Mock<IPtoService>().Object, new CompanyTimeZoneService(_w.Db), _w.Clock, NullLogger<TimeOffDecisionService>.Instance),
        new ActingPersonService(_w.Db));

    [Fact]
    public async Task ClientSuppliedApprover_IsIgnored_ForTimesheets()
    {
        _w.Worked(5, Utc(1, 5, 7), Utc(1, 5, 15), SiteA);
        await _w.Db.SaveChangesAsync();

        await As(Approvals(), ("personId", "5")).Upsert(CompanyId, new UpdateShiftSummaryApprovalRequest
        {
            PersonId = 5, Day = new DateTime(2027, 1, 5), Status = "approved", ApprovedBy = 999,
        });

        var stored = Assert.Single(_w.Db.ShiftSummaryApprovals);
        Assert.Equal(5, stored.ApprovedBy);
        Assert.Equal("approved", stored.Status);
    }

    [Fact]
    public async Task ClientSuppliedApprover_IsIgnored_ForTimeOff()
    {
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 1, CompanyId = CompanyId, PersonId = 5, Type = "Unpaid", StartDate = Wall(1, 5, 0), EndDate = Wall(1, 5, 0) });
        await _w.Db.SaveChangesAsync();

        await As(TimeOff(), (ClaimTypes.NameIdentifier, "uid-1")).ApproveTimeOffRequest(CompanyId, 1, new ApproveTimeOffRequestDto { Approved = true }, approverId: 999);

        var stored = Assert.Single(_w.Db.TimeOffRequests);
        Assert.Null(stored.ApprovedBy);
        Assert.Equal("cu-1", stored.ApprovedByCompanyUserId);
        Assert.Equal("Approved", stored.Status);
    }

    [Fact]
    public async Task UnknownUser_CannotApproveATimesheet()
    {
        var result = await As(Approvals(), ("personId", "50")).Upsert(CompanyId, new UpdateShiftSummaryApprovalRequest { PersonId = 5, Day = new DateTime(2027, 1, 5), Status = "approved" });

        Assert.Equal(403, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Empty(_w.Db.ShiftSummaryApprovals);
    }
}
