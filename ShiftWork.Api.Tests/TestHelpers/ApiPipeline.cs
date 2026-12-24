using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Tests.TestHelpers;

/// <summary>The whole API as it starts, against this test's own database and without its background jobs.</summary>
public sealed class ApiPipeline : WebApplicationFactory<Program>
{
    private readonly string _database = Guid.NewGuid().ToString();

    /// <summary>For a test that needs to see or replace a service.</summary>
    public Action<IServiceCollection>? Replace { get; init; }

    static ApiPipeline()
    {
        foreach (var (name, value) in new[]
        {
            ("FIREBASE_PROJECT_ID", "test-project"), ("DB_CONNECTION_STRING", "Host=unused"), ("AWS_REGION", "us-east-1"),
            ("AWS_ACCESS_KEY_ID", "test"), ("AWS_SECRET_ACCESS_KEY", "test"),
        })
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))) Environment.SetEnvironmentVariable(name, value);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
    {
        services.RemoveAll<DbContextOptions<ShiftWorkContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<ShiftWorkContext>>();
        services.AddDbContext<ShiftWorkContext>(options => options.UseTestDatabase(_database));
        foreach (var job in services.Where(d => d.ServiceType == typeof(IHostedService)
                     && d.ImplementationType?.Assembly == typeof(Program).Assembly).ToList())
            services.Remove(job);
        Replace?.Invoke(services);
    });
}
