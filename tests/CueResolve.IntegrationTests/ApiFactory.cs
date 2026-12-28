using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using CueResolve.Api.Auth;
using CueResolve.Api.Proxy;

namespace CueResolve.IntegrationTests;

/// <summary>Runs the real API against a throwaway Postgres container.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ProxySecret = "test-secret";
    public const string SiteHost = "cueresolve.test";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:18-alpine").Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting("RENDER_GIT_COMMIT", "abc123");
        builder.UseSetting(ProxySecretMiddleware.ConfigKey, ProxySecret);
        builder.UseSetting(AuthSetup.ClientIdKey, "test-client");
        builder.UseSetting(AuthSetup.ClientSecretKey, "test-client-secret");
        builder.ConfigureTestServices(services => services.PostConfigure<GoogleOptions>(
            GoogleDefaults.AuthenticationScheme, options => options.Backchannel = new HttpClient(Google)));
    }

    public string ConnectionString => _db.GetConnectionString();

    public FakeGoogle Google { get; } = new();

    /// <summary>A browser on the real site: requests arrive through the proxy, from our own pages, and redirects are visible.</summary>
    public HttpClient CreateProxiedClient()
    {
        var client = CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri($"https://{SiteHost}") });
        client.DefaultRequestHeaders.Add(ProxySecretMiddleware.SecretHeader, ProxySecret);
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", SiteHost);
        client.DefaultRequestHeaders.Add("X-Client-IP", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        return client;
    }

    public Task InitializeAsync() => _db.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }
}
