using System;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Helpers
{
    /// <summary>AppVersions:{Mobile|Kiosk}:{Android|Ios}:{Minimum|Latest|StoreUrl}. Empty means no limit.</summary>
    public static class AppVersionSettings
    {
        private static readonly Regex Version = new(@"^[0-9]{1,5}(\.[0-9]{1,5}){0,3}\z", RegexOptions.NonBacktracking);

        public static AppVersionDto For(IConfiguration configuration, string? app, string? platform)
        {
            if (app is not ("mobile" or "kiosk") || platform is not ("android" or "ios")) return new AppVersionDto(null, null, null);
            var section = configuration.GetSection($"AppVersions:{app}:{platform}");
            return new AppVersionDto(Number(section["Minimum"]), Number(section["Latest"]), Address(section["StoreUrl"]));
        }

        private static string? Number(string? value) => value?.Trim() is { } text && Version.IsMatch(text) ? text : null;

        private static string? Address(string? value) =>
            Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? value!.Trim() : null;
    }
}
