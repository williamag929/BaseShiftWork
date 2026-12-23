using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

public class KioskAccessFilterTests
{
    private readonly Mock<IKioskDeviceService> _devices = new();
    private HttpContext? _lastRequest;

    private Task<IActionResult?> Run(KioskAccess answer, string[] keys) => Run(answer, "k", null, keys);

    private async Task<IActionResult?> Run(KioskAccess answer, string? key = "k", string? authorization = null, string[]? headers = null)
    {
        _devices.Setup(d => d.CheckAsync("company-a", key, It.IsAny<System.Security.Claims.ClaimsPrincipal>(), 3)).ReturnsAsync(answer);
        _devices.Setup(d => d.IdOfKeyAsync("k")).ReturnsAsync(5);
        var http = _lastRequest = new DefaultHttpContext();
        if (key != null) http.Request.Headers[KioskKeyFilter.Header] = headers ?? new[] { key };
        if (authorization != null) http.Request.Headers.Authorization = authorization;
        http.Request.QueryString = new QueryString("?locationId=3");
        var route = new RouteData();
        route.Values["companyId"] = "company-a";
        var context = new AuthorizationFilterContext(new ActionContext(http, route, new ActionDescriptor()), new List<IFilterMetadata>());

        await new KioskKeyFilter(_devices.Object).OnAuthorizationAsync(context);
        return context.Result;
    }

    [Fact]
    public async Task LetsAnAllowedRequestThrough() => Assert.Null(await Run(KioskAccess.Allowed));

    [Fact]
    public async Task ARefusedKey_Is401() => Assert.Equal(401, Assert.IsType<ObjectResult>(await Run(KioskAccess.KeyRefused)).StatusCode);

    // 503, not 401: installed tablets retry a 5xx, and throw a punch away on a 4xx.
    [Fact]
    public async Task ATabletNotActivatedYet_Is503_SoItKeepsItsPunches() =>
        Assert.Equal(503, Assert.IsType<ObjectResult>(await Run(KioskAccess.ActivationRequired, key: null)).StatusCode);

    // The phone app sends its session, not a tablet key: a 401 makes it renew the session.
    [Fact]
    public async Task AnExpiredSessionWithoutAKey_Is401() =>
        Assert.Equal(401, Assert.IsType<ObjectResult>(await Run(KioskAccess.ActivationRequired, key: null, authorization: "Bearer expired")).StatusCode);

    [Theory]
    [InlineData("k", true)]
    [InlineData(null, false)]
    public async Task MarksARequestThatCameWithATabletKey(string? key, bool expected)
    {
        await Run(KioskAccess.Allowed, key);

        Assert.Equal(expected ? (object)5 : null, _lastRequest!.Items[KioskKeyFilter.ActivatedTablet]);
    }

    [Fact]
    public async Task ARequestWithTwoKeyHeaders_IsRefused()
    {
        _devices.Setup(d => d.CheckAsync("company-a", It.IsAny<string>(), It.IsAny<System.Security.Claims.ClaimsPrincipal>(), 3)).ReturnsAsync(KioskAccess.Allowed);

        Assert.Equal(401, Assert.IsType<ObjectResult>(await Run(KioskAccess.Allowed, new[] { "k", "other" })).StatusCode);
    }

    [Fact]
    public void EveryAnonymousKioskEndpointOfACompany_ChecksTheTabletKey()
    {
        var unchecked_ = new[] { typeof(KioskController), typeof(KioskPhotosController), typeof(PeopleController) }
            .SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => m.IsDefined(typeof(AllowAnonymousAttribute)) && c.GetCustomAttributes<RouteAttribute>()
                    .Any(r => (r.Template + "/" + m.GetCustomAttribute<HttpMethodAttribute>()?.Template).Contains("{companyId}")))
                .Where(m => !m.IsDefined(typeof(RequireKioskKeyAttribute)) && !c.IsDefined(typeof(RequireKioskKeyAttribute)))
                .Select(m => $"{c.Name}.{m.Name}"))
            .ToArray();

        Assert.Empty(unchecked_);
    }
}
