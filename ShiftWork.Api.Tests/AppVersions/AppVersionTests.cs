using System.Net;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.AppVersions;

public class AppVersionTests
{
    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    [Fact]
    public void GivesWhatIsConfiguredForTheAppAndPlatform()
    {
        var settings = Settings(("AppVersions:Mobile:Android:Minimum", "1.2.0"), ("AppVersions:Mobile:Android:Latest", " 1.4.0 "), ("AppVersions:Mobile:Android:StoreUrl", "https://play.google.com/store/apps/details?id=com.loqzen.mobile"));
        Assert.Equal(new AppVersionDto("1.2.0", "1.4.0", "https://play.google.com/store/apps/details?id=com.loqzen.mobile"), AppVersionSettings.For(settings, "mobile", "android"));
        Assert.Equal(new AppVersionDto(null, null, null), AppVersionSettings.For(settings, "mobile", "ios"));
    }

    [Theory]
    [InlineData("soon")]
    [InlineData("")]
    [InlineData("1.2.x")]
    public void WhatIsNotAVersionOrAnAddress_SetsNoLimit(string bad)
    {
        var settings = Settings(("AppVersions:Kiosk:Ios:Minimum", bad), ("AppVersions:Kiosk:Ios:StoreUrl", "javascript:alert(1)"));
        Assert.Equal(new AppVersionDto(null, null, null), AppVersionSettings.For(settings, "kiosk", "ios"));
    }

    [Theory]
    [InlineData("mobile/1.2.0 (android)", "mobile 1.2.0 android")]
    [InlineData("kiosk/1.0.0 (ios)", "kiosk 1.0.0 ios")]
    [InlineData("mobile/1.0\nfake log line", null)]
    [InlineData(null, null)]
    public void TheClientHeader_IsReadOnlyWhenItHasItsShape(string? header, string? read) => Assert.Equal(read, ClientVersionLog.Read(header));

    [Theory]
    [InlineData("/api/app-versions?app=mobile&platform=android", HttpStatusCode.OK)]
    [InlineData("/api/auth/account/deletion", HttpStatusCode.Unauthorized)]
    public async Task TheRoutes(string route, HttpStatusCode expected)
    {
        using var api = new ApiPipeline();
        var answer = await api.CreateClient().GetAsync("https://localhost" + route);
        Assert.Equal(expected, answer.StatusCode);
    }

    [Fact]
    public void AnAnswerIsNotKeptForLong()
    {
        var route = typeof(ShiftWork.Api.Controllers.AppVersionsController).GetMethod("Get")!;
        var cache = (Microsoft.AspNetCore.Mvc.ResponseCacheAttribute)route.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.ResponseCacheAttribute), false).Single();
        Assert.Equal(60, cache.Duration);
    }
}
