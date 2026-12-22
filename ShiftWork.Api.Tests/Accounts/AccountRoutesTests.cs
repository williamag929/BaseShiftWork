using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Accounts;

public class AccountRoutesTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    public void Dispose() => _w.Dispose();

    private AccountController As(System.Security.Claims.ClaimsPrincipal user) => new(_w.Accounts, _w.Sessions, _w.Get<ISecondStepService>(), _w.Get<IInvitationService>(), new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = "Production" })
    { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } } };

    [Fact]
    public async Task SessionOfAnotherAccount_Is404()
    {
        _w.Account("ana@x.com");
        await _w.SignIn("ana@x.com");
        var other = _w.Account("luis@x.com").Id;
        var session = _w.Db.AccountSessions.Single().SessionId;
        var result = Assert.IsType<ObjectResult>(await As(await _w.In(null, other)).EndSession(session));
        Assert.Equal(404, result.StatusCode);
        Assert.Null(_w.Db.AccountSessions.Single().EndedAt);
    }

    [Fact]
    public async Task OlderLogins_CannotUseTheAccountRoutes() => Assert.IsType<UnauthorizedResult>(await As(AccountsWorld.Firebase("uid")).Me());

    [Theory]
    [InlineData("10.0.0.9", "10.0.0.9", "1.2.3.4", "1.2.3.4")]
    [InlineData("10.0.0.0/24", "10.0.0.9", "1.2.3.4", "1.2.3.4")]
    [InlineData("10.0.0.9", "8.8.8.8", "1.2.3.4", "8.8.8.8")]
    [InlineData("10.0.0.9", "10.0.0.9", "6.6.6.6, 1.2.3.4", "1.2.3.4")]
    public async Task ForwardedAddress_CountsOnlyFromATrustedProxy(string trusted, string caller, string header, string expected)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(caller);
        http.Request.Headers["X-Forwarded-For"] = header;
        await new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(ClientAddress.Options(trusted)!)).Invoke(http);
        Assert.Equal(expected, ClientAddress.Of(http));
    }

    [Theory]
    [InlineData("172.18.0.1", true)]
    [InlineData("::ffff:10.1.2.3", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    public void AddressesInsideOurNetwork_AreShared(string ip, bool shared)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        Assert.Equal(shared, ClientAddress.IsShared(http));
        Assert.Null(ClientAddress.Options(" "));
    }
}
