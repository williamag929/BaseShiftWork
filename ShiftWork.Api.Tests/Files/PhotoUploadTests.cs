using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.Files;

public class PhotoUploadTests
{
    private readonly Mock<IAwsS3Service> _s3 = new();

    private AwsS3BucketController Controller(int status = 200, string message = "https://s3.example/p.jpg")
    {
        _s3.Setup(s => s.UploadFileAsync(It.IsAny<string>(), It.IsAny<IFormFile>()))
            .ReturnsAsync(new AwsS3Response { StatusCode = status, Message = message });
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["KioskSettings:PhotoBucket"] = "our-photos" })
            .Build();
        return new AwsS3BucketController(_s3.Object, config, NullLogger<AwsS3BucketController>.Instance);
    }

    [Theory]
    [InlineData("shiftwork-photos")]
    [InlineData("somebody-elses-bucket")]
    public async Task ThePhotoGoesToOurBucket_WhateverNameTheAppSends(string sent)
    {
        var file = TestFiles.Jpeg();

        var ok = Assert.IsType<OkObjectResult>(await Controller().AddFileToS3(sent, file));

        Assert.Equal("https://s3.example/p.jpg", ok.Value!.GetType().GetProperty("url")!.GetValue(ok.Value));
        _s3.Verify(s => s.UploadFileAsync("our-photos", file), Times.Once);
        _s3.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AFileThatIsNotAPhoto_IsRefused()
    {
        var page = TestFiles.File("<html></html>"u8.ToArray(), "image/jpeg", "p.jpg");
        var declaredAsPage = TestFiles.File(TestFiles.JpegBytes, "text/html", "p.html");

        Assert.IsType<BadRequestObjectResult>(await Controller().AddFileToS3("x", page));
        Assert.IsType<BadRequestObjectResult>(await Controller().AddFileToS3("x", declaredAsPage));
        Assert.IsType<BadRequestObjectResult>(await Controller().AddFileToS3("x", null));
        _s3.Verify(s => s.UploadFileAsync(It.IsAny<string>(), It.IsAny<IFormFile>()), Times.Never);
    }

    [Fact]
    public async Task APhotoOverTheLimit_IsRefused()
    {
        var file = TestFiles.File(TestFiles.JpegBytes, "image/jpeg", "p.jpg", AwsS3BucketController.MaxBytes + 1);
        Assert.IsType<BadRequestObjectResult>(await Controller().AddFileToS3("x", file));
    }

    [Fact]
    public async Task WhenStorageFails_TheAnswerDoesNotDescribeIt()
    {
        var result = Assert.IsType<ObjectResult>(
            await Controller(404, "Bucket 'our-photos' not found in region 'us-east-1'").AddFileToS3("x", TestFiles.Jpeg()));

        Assert.Equal(502, result.StatusCode);
        Assert.DoesNotContain("our-photos", System.Text.Json.JsonSerializer.Serialize(result.Value));
    }

    [Fact]
    public void ThisControllerOnlyUploads()
    {
        var routes = typeof(AwsS3BucketController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .Select(a => $"{a.HttpMethods.Single()} {a.Template}");

        Assert.Equal(new[] { "POST file/{bucketName}" }, routes);
        Assert.NotNull(typeof(AwsS3BucketController).GetMethod(nameof(AwsS3BucketController.AddFileToS3))!.GetCustomAttribute<AuthorizeAttribute>());
    }
}
