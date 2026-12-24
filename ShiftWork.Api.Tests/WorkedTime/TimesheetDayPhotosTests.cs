using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.WorkedTime;

/// <summary>A face is shown only to whoever may correct or approve the day, and only from our own storage.</summary>
public class TimesheetDayPhotosTests : IDisposable
{
    private const string Ours = "https://our-photos.s3.amazonaws.com/in.jpg?Signature=old";
    private readonly WorkedTimeWorld _w = new();
    private readonly IConfiguration _configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["KioskSettings:PhotoBucket"] = "our-photos" }).Build();

    public TimesheetDayPhotosTests() => _w.Person(5, "Luis");

    public void Dispose() => _w.Dispose();

    private async Task<TimesheetDayDto> Read(params string[] allowed)
    {
        await _w.Db.SaveChangesAsync();
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, object? _, string policy) =>
                allowed.Contains(policy) ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        var acting = new Mock<IActingPersonService>();
        acting.Setup(a => a.ResolveAsync(It.IsAny<ClaimsPrincipal>(), CompanyId)).ReturnsAsync(new ActingPerson(null, "cu-x"));
        var days = new TimesheetDayService(_w.Db, _w.Service(), new CompanyTimeZoneService(_w.Db), new Mock<IPeopleService>().Object, _w.Planned(), _w.Clock);
        var controller = new TimesheetDaysController(days, acting.Object, new OwnHoursService(_w.Db, _w.Summaries()), authorization.Object, _configuration)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        return Assert.IsType<TimesheetDayDto>(Assert.IsType<OkObjectResult>(await controller.Get(CompanyId, 5, Day(1, 5))).Value);
    }

    private void Punched(string clockInPhoto, string clockOutPhoto = "https://elsewhere.example/out.jpg")
    {
        _w.Punch(5, "clockin", Utc(1, 5, 7), SiteA).PhotoUrl = clockInPhoto;
        _w.Punch(5, "clockout", Utc(1, 5, 15), SiteA).PhotoUrl = clockOutPhoto;
    }

    [Theory]
    [InlineData("shift-events.update")]
    [InlineData("shift-summary-approvals.update")]
    public async Task WhoMayCorrectOrApprove_GetsOurPhotos_AsFreshLinks(string policy)
    {
        Punched(Ours);

        var day = await Read(policy);

        // The tablet can send any address: nothing of it is loaded.
        Assert.Equal(new[] { Ours, null }, Assert.Single(day.Shifts).Photos!.Select(p => p.PhotoUrl));
        var s3 = new Mock<IAmazonS3>();
        s3.Setup(s => s.GetPreSignedURL(It.IsAny<GetPreSignedUrlRequest>()))
            .Returns<GetPreSignedUrlRequest>(r => $"https://signed/{r.BucketName}/{r.Key}");
        var links = new PhotoLinks(s3.Object, _configuration, NullLogger<PhotoLinks>.Instance);
        var sent = JsonSerializer.Serialize(day, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { links.SignPhotoUrls } },
        });
        Assert.Contains("https://signed/our-photos/in.jpg", sent);
        Assert.DoesNotContain("Signature=old", sent);
    }

    [Fact]
    public async Task WhoMayOnlyReadTheHours_GetsNoPhotos()
    {
        Punched(Ours);

        Assert.Null(Assert.Single((await Read("schedule-shift-summaries.read")).Shifts).Photos);
    }
}
