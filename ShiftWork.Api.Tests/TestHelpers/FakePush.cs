using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using ShiftWork.Api.Data;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Tests.TestHelpers;

/// <summary>
/// Creates a PushNotificationService wired to a no-op HTTP handler so tests
/// never make real network calls and push failures don't cause test noise.
/// </summary>
internal static class FakePush
{
    /// <param name="sent">Receives the body of every request, to see what was sent.</param>
    public static PushNotificationService Create(ShiftWorkContext context, List<string>? sent = null, INotificationService? mail = null)
    {
        var handler = new NullHttpMessageHandler(sent);
        var factory = new SingletonHttpClientFactory(handler);
        var config = new ConfigurationBuilder().Build();
        var notificationService = mail ?? new NotificationService(config, NullLogger<NotificationService>.Instance);
        var localizer = new NotificationLocalizer(new TestHostEnvironment(), NullLogger<NotificationLocalizer>.Instance);
        return new PushNotificationService(factory, context, NullLogger<PushNotificationService>.Instance, notificationService, localizer);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string ApplicationName { get; set; } = "ShiftWork.Api.Tests";
        public string EnvironmentName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } =
            new PhysicalFileProvider(AppContext.BaseDirectory);
    }

    private sealed class NullHttpMessageHandler : HttpMessageHandler
    {
        private readonly List<string>? _sent;
        public NullHttpMessageHandler(List<string>? sent) => _sent = sent;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            _sent?.Add(body);
            var answer = body.Contains("[refused]") ? "{\"data\":[{\"status\":\"error\",\"details\":{\"error\":\"DeviceNotRegistered\"}}]}" : "{}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer) };
        }
    }

    private sealed class SingletonHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public SingletonHttpClientFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }
}
