using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Moq;

namespace ShiftWork.Api.Tests.TestHelpers;

public static class TestAuthorization
{
    public static IAuthorizationService Allowing(bool allowed = true)
    {
        var service = new Mock<IAuthorizationService>();
        service.Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync(allowed ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        return service.Object;
    }
}
