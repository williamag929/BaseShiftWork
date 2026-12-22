using System;

namespace ShiftWork.Api.Helpers
{
    /// <summary>Links in emails always point to our own web, never to an address sent by a client.</summary>
    public static class PublicLinks
    {
        public const string Default = "https://app.loqzen.com";

        public static string For(string path)
        {
            var root = Environment.GetEnvironmentVariable("APP_BASE_URL");
            return $"{(string.IsNullOrWhiteSpace(root) ? Default : root.Trim()).TrimEnd('/')}/{path.TrimStart('/')}";
        }
    }
}
