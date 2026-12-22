using System;
using Microsoft.AspNetCore.Http;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Helpers
{
    /// <summary>The renewal token of a browser. Page scripts can't read it, and it is only sent to api/auth.</summary>
    public static class WebSessionCookie
    {
        public const string Name = "__Secure-loqzen";
        private const string Path = "/api/auth";

        public static string? Read(HttpRequest request) => request.Cookies.TryGetValue(Name, out var token) && !string.IsNullOrEmpty(token) ? token : null;

        public static void Write(HttpResponse response, SessionTokens tokens)
        {
            var options = Options();
            // Without an expiry the browser forgets it when it closes.
            if (tokens.Remember) options.Expires = new DateTimeOffset(DateTime.SpecifyKind(tokens.SessionExpiresAt, DateTimeKind.Utc));
            response.Cookies.Append(Name, tokens.RenewalToken, options);
        }

        public static void Clear(HttpResponse response) => response.Cookies.Delete(Name, Options());

        /// <summary>
        /// The browser adds the cookie by itself, so another page could ask for a renewal. Browsers always say which
        /// page is asking, and only ours may.
        /// </summary>
        public static bool SameOrigin(HttpRequest request, bool development)
        {
            var origin = request.Headers.Origin.ToString();
            if (string.IsNullOrEmpty(origin)) return false;
            return string.Equals(origin, OurOrigin, StringComparison.OrdinalIgnoreCase) || (development && origin == "http://localhost:4200");
        }

        private static string OurOrigin => new Uri(PublicLinks.For("/")).GetLeftPart(UriPartial.Authority);

        private static CookieOptions Options() => new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = Path };
    }
}
