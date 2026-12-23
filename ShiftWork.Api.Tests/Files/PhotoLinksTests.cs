using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.Files;

public class PhotoLinksTests
{
    private readonly Mock<IAmazonS3> _s3 = new();
    private readonly PhotoLinks _links;

    public PhotoLinksTests()
    {
        _s3.Setup(s => s.GetPreSignedURL(It.IsAny<GetPreSignedUrlRequest>()))
            .Returns<GetPreSignedUrlRequest>(r => $"https://signed/{r.BucketName}/{r.Key}");
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["KioskSettings:PhotoBucket"] = "our-photos" }).Build();
        _links = new PhotoLinks(_s3.Object, config, NullLogger<PhotoLinks>.Instance);
    }

    [Theory]
    [InlineData("https://our-photos.s3.amazonaws.com/a.jpg?AWSAccessKeyId=x&Expires=1&Signature=y")]
    [InlineData("https://our-photos.s3.us-east-2.amazonaws.com/a.jpg?X-Amz-Signature=y")]
    [InlineData("https://s3.amazonaws.com/our-photos/a.jpg?Signature=y")]
    public void OurPhoto_GetsANewLink(string saved) =>
        Assert.Equal("https://signed/our-photos/a.jpg", _links.Fresh(saved));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a link")]
    [InlineData("https://example.com/a.jpg")]
    [InlineData("https://other.s3.amazonaws.com/a.jpg")]
    [InlineData("https://s3.amazonaws.com/other/a.jpg")]
    [InlineData("https://our-photos.s3.evil.com/a.jpg")]
    // Report photos belong to one company; a link typed into a profile must not open them.
    [InlineData("https://our-photos.s3.amazonaws.com/reports/co-2/r/a.jpg")]
    [InlineData("https://our-photos.s3.amazonaws.com/reports%2Fco-2%2Fr%2Fa.jpg")]
    public void AnythingElse_StaysAsItIs(string? saved) => Assert.Equal(saved, _links.Fresh(saved));

    [Fact]
    public void WhenItCannotBeSigned_TheSavedLinkStays()
    {
        _s3.Setup(s => s.GetPreSignedURL(It.IsAny<GetPreSignedUrlRequest>())).Throws(new AmazonS3Exception("no credentials"));
        const string saved = "https://our-photos.s3.amazonaws.com/a.jpg?Signature=y";
        Assert.Equal(saved, _links.Fresh(saved));
    }

    [Fact]
    public void EveryPhotoUrlTheApiSends_IsFresh_AndStillReadsBack()
    {
        var json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { _links.SignPhotoUrls } }
        };
        const string saved = "https://our-photos.s3.amazonaws.com/a.jpg?Signature=y";

        var person = JsonSerializer.Serialize(new PersonDto { Name = "Marta", PhotoUrl = saved }, json);
        var login = JsonSerializer.Serialize(new { photoUrl = saved, name = "Marta" }, json);

        Assert.Contains("https://signed/our-photos/a.jpg", person);
        Assert.Contains("\"name\":\"Marta\"", person);
        Assert.Contains("https://signed/our-photos/a.jpg", login);
        Assert.Equal(saved, JsonSerializer.Deserialize<PersonDto>($"{{\"photoUrl\":\"{saved}\"}}", json)!.PhotoUrl);
    }

    [Fact]
    public async Task TheWholePhotoIsSent_FromItsFirstByte()
    {
        long? position = null, length = null;
        _s3.Setup(s => s.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PutObjectRequest, CancellationToken>((r, _) => { position = r.InputStream.Position; length = r.InputStream.Length; })
            .ReturnsAsync(new PutObjectResponse { HttpStatusCode = System.Net.HttpStatusCode.OK });
        _s3.Setup(s => s.Config).Returns(new AmazonS3Config());

        var stored = await new AwsS3Service(_s3.Object, NullLogger<AwsS3Service>.Instance).UploadFileAsync("our-photos", TestFiles.Jpeg());

        Assert.Equal(200, stored.StatusCode);
        Assert.Equal(0, position);
        Assert.Equal(TestFiles.JpegBytes.Length, length);
    }
}
