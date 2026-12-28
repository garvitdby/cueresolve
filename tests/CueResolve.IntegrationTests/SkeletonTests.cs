using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CueResolve.Api.Proxy;
using CueResolve.Api.Status;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.IntegrationTests;

public class SkeletonTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Status_returns_a_value_read_from_the_database()
    {
        var status = await factory.CreateProxiedClient().GetFromJsonAsync<StatusResponse>("/api/status");

        Assert.NotNull(status);
        Assert.Equal("abc123", status.Commit);
        Assert.InRange(status.DatabaseTime, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(db.Database.GetMigrations().Last(), status.SchemaVersion);
    }

    [Fact]
    public async Task Health_is_open_to_the_host()
    {
        var response = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task Calls_that_bypass_the_proxy_are_rejected(string? secret)
    {
        var client = factory.CreateClient();
        if (secret is not null) client.DefaultRequestHeaders.Add(ProxySecretMiddleware.SecretHeader, secret);

        var response = await client.GetAsync("/api/status");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Data_protection_keys_are_stored_in_the_database()
    {
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("x");

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.DataProtectionKeys.AnyAsync());
    }
}
