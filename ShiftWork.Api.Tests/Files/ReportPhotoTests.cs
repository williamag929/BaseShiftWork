using System.Security.Claims;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.Files;

public class ReportPhotoTests
{
    private const string CompanyId = "co-1";
    private static readonly Guid ReportId = Guid.NewGuid();

    private readonly Mock<IAmazonS3> _s3 = new();
    private readonly Mock<IDailyReportService> _reports = new();
    private readonly List<PutObjectRequest> _stored = new();
    private readonly DailyReportsController _sut;

    public ReportPhotoTests()
    {
        _s3.Setup(s => s.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PutObjectRequest, CancellationToken>((r, _) => _stored.Add(r))
            .ReturnsAsync(new PutObjectResponse());
        _s3.Setup(s => s.GetPreSignedURL(It.IsAny<GetPreSignedUrlRequest>()))
            .Returns<GetPreSignedUrlRequest>(r => $"https://signed/{r.BucketName}/{r.Key}");
        _reports.Setup(r => r.ExistsAsync(ReportId, CompanyId)).ReturnsAsync(true);
        _reports.Setup(r => r.AddMediaAsync(ReportId, CompanyId, 7, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Guid?>()))
            .ReturnsAsync((Guid _, string _, int person, string type, string url, string? caption, Guid? _) =>
                new ReportMedia { MediaId = Guid.NewGuid(), PersonId = person, MediaType = type, MediaUrl = url, Caption = caption });

        var acting = new Mock<IActingPersonService>();
        acting.Setup(a => a.ResolveAsync(It.IsAny<ClaimsPrincipal>(), CompanyId)).ReturnsAsync(new ActingPerson(7, null));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["KioskSettings:PhotoBucket"] = "our-photos" }).Build();
        var photos = new ReportPhotoStore(_s3.Object, config, NullLogger<ReportPhotoStore>.Instance);
        _sut = new DailyReportsController(_reports.Object, acting.Object, photos, NullLogger<DailyReportsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private Task<ActionResult<ReportMediaDto>> Add(IFormFile? file, string type = "Photo", string? caption = null) =>
        _sut.AddMedia(CompanyId, 1, ReportId, file, type, caption);

    [Fact]
    public async Task APhotoIsStored_AndComesBackWithALinkThatOpensIt()
    {
        var dto = Assert.IsType<ReportMediaDto>(Assert.IsType<OkObjectResult>((await Add(TestFiles.Jpeg())).Result).Value);

        var put = Assert.Single(_stored);
        Assert.Equal("our-photos", put.BucketName);
        Assert.StartsWith($"reports/{CompanyId}/{ReportId}/", put.Key);
        Assert.EndsWith(".jpg", put.Key);
        Assert.Equal($"https://signed/our-photos/{put.Key}", dto.MediaUrl);
        _reports.Verify(r => r.AddMediaAsync(ReportId, CompanyId, 7, "Photo", put.Key, null, null), Times.Once);
    }

    [Theory]
    [InlineData("png", "image/png")]
    [InlineData("webp", "image/webp")]
    [InlineData("heic", "image/heic")]
    public async Task TheStoredTypeComesFromTheFile_NotFromItsName(string kind, string expected)
    {
        var bytes = kind switch { "png" => TestFiles.PngBytes, "webp" => TestFiles.WebpBytes, _ => TestFiles.HeicBytes };

        await Add(TestFiles.File(bytes, "text/html", "../../x.html"));

        var put = Assert.Single(_stored);
        Assert.Equal(expected, put.ContentType);
        Assert.EndsWith("." + kind, put.Key);
        Assert.DoesNotContain("..", put.Key);
    }

    [Fact]
    public async Task ANoteKeepsItsText_AndStoresNoFile()
    {
        var note = TestFiles.File("hola"u8.ToArray(), "text/plain", "note.txt");

        var dto = Assert.IsType<ReportMediaDto>(Assert.IsType<OkObjectResult>((await Add(note, "Note", "hola")).Result).Value);

        Assert.Equal("hola", dto.Caption);
        Assert.Equal("", dto.MediaUrl);
        Assert.Empty(_stored);
    }

    [Fact]
    public async Task WhatIsNotAPhoto_IsRefused()
    {
        async Task Refused(IFormFile? file, string type, string? caption = null) =>
            Assert.Equal(400, Assert.IsAssignableFrom<ObjectResult>((await Add(file, type, caption)).Result).StatusCode);

        await Refused(null, "Photo");
        await Refused(TestFiles.File("<html></html>"u8.ToArray(), "image/jpeg", "p.jpg"), "Photo");
        await Refused(TestFiles.Jpeg(), "Video");
        await Refused(null, "Note", " ");
        Assert.Empty(_stored);
    }

    [Fact]
    public async Task AReportOfAnotherCompany_StoresNothing()
    {
        _reports.Setup(r => r.ExistsAsync(ReportId, CompanyId)).ReturnsAsync(false);

        Assert.IsType<NotFoundResult>((await Add(TestFiles.Jpeg())).Result);
        Assert.Empty(_stored);
    }

    [Fact]
    public async Task WhenStorageFails_ThePhotoIsNotListed()
    {
        _s3.Setup(s => s.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("down"));

        var result = Assert.IsType<ObjectResult>((await Add(TestFiles.Jpeg())).Result);

        Assert.Equal(502, result.StatusCode);
        _reports.Verify(r => r.AddMediaAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Guid?>()), Times.Never);
    }

    // Outside us-east-1 a link longer than seven days cannot be made, and new buckets refuse the older signature.
    [Theory]
    [InlineData("us-east-1")]
    [InlineData("us-east-2")]
    public void LinksAreSignedInAFormEveryBucketAccepts(string region)
    {
        S3PresignHelper.UseCurrentSignature();
        using var s3 = new AmazonS3Client(new BasicAWSCredentials("a", "b"), RegionEndpoint.GetBySystemName(region));
        var photos = new ReportPhotoStore(s3, new ConfigurationBuilder().Build(), NullLogger<ReportPhotoStore>.Instance);

        Assert.Contains("X-Amz-Signature=", photos.LinkFor("reports/co-1/r/p.jpg"));
        Assert.Contains("X-Amz-Signature=", AwsS3Service.LinkFor(s3, "our-photos", "p.jpg"));
    }

    [Fact]
    public async Task RemovingAPhoto_AlsoRemovesTheStoredFile()
    {
        var mediaId = Guid.NewGuid();
        _reports.Setup(r => r.RemoveMediaAsync(mediaId, ReportId, CompanyId))
            .ReturnsAsync(new ReportMedia { MediaType = "Photo", MediaUrl = "reports/co-1/r/p.jpg" });

        Assert.IsType<NoContentResult>(await _sut.RemoveMedia(CompanyId, 1, ReportId, mediaId));

        _s3.Verify(s => s.DeleteObjectAsync("our-photos", "reports/co-1/r/p.jpg", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AReportThatIsRead_BringsLinksToItsPhotos()
    {
        var media = new List<ReportMedia>
        {
            new() { MediaType = "Photo", MediaUrl = "reports/co-1/r/p.jpg" },
            new() { MediaType = "Photo", MediaUrl = "reports/co-1/r/4a_photo_1.jpg" }, // saved when the file itself was discarded
            new() { MediaType = "Note", MediaUrl = "reports/co-1/r/old_note.txt", Caption = "hola" },
        };
        _reports.Setup(r => r.GetReportsAsync(CompanyId, 1, null, null, null))
            .ReturnsAsync(new List<LocationDailyReport> { new() { ReportId = ReportId, CompanyId = CompanyId, Media = media } });

        var page = Assert.IsType<PagedResultDto<DailyReportDto>>(
            Assert.IsType<OkObjectResult>((await _sut.GetReports(CompanyId, 1)).Result).Value);

        Assert.Equal(new[] { "https://signed/our-photos/reports/co-1/r/p.jpg", "", "" }, page.Items.Single().Media.Select(m => m.MediaUrl));
    }
}
