using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using CueResolve.Api.Proxy;

namespace CueResolve.IntegrationTests;

/// <summary>Runs the real API against a throwaway Postgres container.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ProxySecret = "test-secret";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:18-alpine").Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting(ProxySecretMiddleware.ConfigKey, ProxySecret);
    }

    public HttpClient CreateProxiedClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(ProxySecretMiddleware.SecretHeader, ProxySecret);
        return client;
    }

    public Task InitializeAsync() => _db.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }
}
