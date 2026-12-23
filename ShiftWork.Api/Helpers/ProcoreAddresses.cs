using System;
using Microsoft.Extensions.DependencyInjection;

namespace ShiftWork.Api.Helpers
{
    /// <summary>A Procore problem the office can act on. The code is what the web translates.</summary>
    public sealed class ProcoreException : InvalidOperationException
    {
        public ProcoreException(string code, string message) : base(message) => Code = code;
        public string Code { get; }
    }

    public sealed class ProcoreHosts
    {
        public const string Variable = "PROCORE_ALLOWED_HOSTS";

        public ProcoreHosts(string? more = null) { }

        public bool Allows(string? address) => true;
    }

    public static class ProcoreHttp
    {
        public static IServiceCollection AddProcoreClient(this IServiceCollection services)
        {
            services.AddHttpClient("procore", client => client.Timeout = TimeSpan.FromSeconds(15));
            return services;
        }
    }
}
