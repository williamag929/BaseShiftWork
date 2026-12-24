using System;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ShiftWork.Api.Helpers
{
    /// <summary>The apps say their name and version in a header, so the log shows which versions are in use.</summary>
    public static class ClientVersionLog
    {
        public const string Header = "X-Loqzen-App";

        // The header is written by whoever calls, so only this exact shape reaches the log.
        private static readonly Regex Shape = new(@"^(mobile|kiosk|web)/([0-9A-Za-z.\-]{1,30}) \((android|ios|web)\)\z", RegexOptions.NonBacktracking);

        public static string? Read(string? header) =>
            header != null && Shape.Match(header) is { Success: true } m ? $"{m.Groups[1].Value} {m.Groups[2].Value} {m.Groups[3].Value}" : null;

        public static IApplicationBuilder UseClientVersionLog(this IApplicationBuilder app)
        {
            // Its own small cache: made-up versions can't grow without end or push anything else out.
            var seen = new MemoryCache(new MemoryCacheOptions { SizeLimit = 1000 });
            var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("ShiftWork.Api.ClientVersion");
            return app.Use((context, next) =>
            {
                if (Read(context.Request.Headers[Header]) is { } client && !seen.TryGetValue(client, out _))
                {
                    seen.Set(client, true, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1) });
                    logger.LogInformation("App version in use: {ClientApp}", client);
                }
                return next(context);
            });
        }
    }
}
