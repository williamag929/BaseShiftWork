using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ShiftWork.Api.Helpers
{
    /// <summary>A Procore problem the office can act on. The code is what the web translates.</summary>
    public sealed class ProcoreException : InvalidOperationException
    {
        public ProcoreException(string code, string message) : base(message) => Code = code;
        public string Code { get; }
    }

    /// <summary>Where the Procore secret and tokens may be sent.</summary>
    public sealed class ProcoreHosts
    {
        public const string Variable = "PROCORE_ALLOWED_HOSTS";

        // Production, developer and monthly sandboxes, and the US02 zone, as Procore's documentation lists them.
        private static readonly string[] Known =
        {
            "api.procore.com", "login.procore.com", "us02.procore.com",
            "sandbox.procore.com", "login-sandbox.procore.com",
            "api-monthly.procore.com", "login-sandbox-monthly.procore.com",
        };

        private readonly HashSet<string> _hosts;

        /// <param name="more">Further host names, separated by commas.</param>
        public ProcoreHosts(string? more = null) => _hosts = new HashSet<string>(
            Known.Concat((more ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
            StringComparer.OrdinalIgnoreCase);

        public bool Allows(string? address) =>
            Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0
            && _hosts.Contains(uri.IdnHost);
    }

    public static class ProcoreHttp
    {
        public static IServiceCollection AddProcoreClient(this IServiceCollection services)
        {
            services.AddHttpClient("procore", client => client.Timeout = TimeSpan.FromSeconds(15))
                // A redirect would carry the request to an address nobody checked.
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
            return services;
        }
    }
}
