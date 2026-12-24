using Microsoft.AspNetCore.Hosting;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Problems;

/// <summary>The web page is on another address: a header it may not read is no header to it.</summary>
public class ProblemCodesCorsTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task ThePageMayReadTheProblemCodes(string environment)
    {
        using var api = new ApiPipeline();
        using var client = api.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("JwtSettings:SecretKey", Convert.ToBase64String(Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).Concat(Guid.NewGuid().ToByteArray()).ToArray()));
        }).CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/companies/co/people");
        request.Headers.Add("Origin", "https://app.loqzen.com");

        var response = await client.SendAsync(request);

        Assert.True(response.Headers.TryGetValues("Access-Control-Expose-Headers", out var exposed), "no header is exposed to the page");
        Assert.Contains("X-Problem-Codes", string.Join(",", exposed!));
    }
}
