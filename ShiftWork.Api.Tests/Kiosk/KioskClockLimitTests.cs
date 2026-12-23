using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

public class KioskClockLimitTests
{
    private readonly IServiceProvider _services = new ServiceCollection().AddSingleton(new KioskClockLimiter()).BuildServiceProvider();

    private async Task<IActionResult?> SendAsync(string company, int person)
    {
        var http = new DefaultHttpContext { RequestServices = _services };
        var route = new RouteData();
        route.Values["companyId"] = company;
        var action = new ActionContext(http, route, new ActionDescriptor());
        var context = new ActionExecutingContext(action, new List<IFilterMetadata>(),
            new Dictionary<string, object?> { ["request"] = new KioskClockRequest { PersonId = person } }, new object());

        await new KioskClockLimitAttribute().OnActionExecutionAsync(context,
            () => Task.FromResult(new ActionExecutedContext(action, new List<IFilterMetadata>(), new object())));
        return context.Result;
    }

    [Fact]
    public async Task OnePersonOfOneCompany_IsSlowedDown_AndNobodyElse()
    {
        for (var i = 0; i < KioskClockLimiter.PerMinute; i++) Assert.Null(await SendAsync("a", 1));

        Assert.Equal(429, Assert.IsType<ObjectResult>(await SendAsync("a", 1)).StatusCode);
        Assert.Null(await SendAsync("a", 2));
        Assert.Null(await SendAsync("b", 1));
    }

    [Fact]
    public void TheClockEndpoint_IsLimited() =>
        Assert.True(typeof(KioskController).GetMethod(nameof(KioskController.ClockFromKiosk))!
            .IsDefined(typeof(KioskClockLimitAttribute), false));
}
