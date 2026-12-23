using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.People;

public class WebhookSigningTests
{
    private readonly Mock<ILogger<WebhookService>> _log = new();
    private int _sent;

    private WebhookService Sut(string? key)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WEBHOOK_URL"] = "https://hooks.example.test/in", ["WEBHOOK_SECRET_KEY"] = key,
        }).Build();
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(new Receiver(() => _sent++)));
        return new WebhookService(config, _log.Object, factory.Object);
    }

    [Theory]
    [InlineData("")]
    [InlineData("your-webhook-secret-key")]
    [InlineData("thirty-one-characters-000000000")]
    public async Task WithoutAKeyOfItsOwn_NothingIsSent(string key)
    {
        Assert.False(await Sut(key).SendWebhookAsync(WebhookEventType.EmployeeCreated, new { id = 1 }));

        Assert.Equal(0, _sent);
        _log.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), null,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public async Task WithAKey_ItIsSent()
    {
        Assert.True(await Sut("a-webhook-key-that-is-long-enough-000000").SendWebhookAsync(WebhookEventType.EmployeeCreated, new { id = 1 }));

        Assert.Equal(1, _sent);
    }

    private sealed class Receiver(Action received) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            received();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
