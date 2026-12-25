using System.Net;
using System.Net.Http.Json;
using System.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CueResolve.Api.Auth;
using CueResolve.Api.Security;
using CueResolve.Infrastructure.Identity;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.IntegrationTests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Visitor_has_no_session()
    {
        Assert.Null((await Session(factory.CreateProxiedClient())).User);
    }

    [Fact]
    public async Task Google_sign_in_creates_a_session_and_returns_to_the_page()
    {
        var client = factory.CreateProxiedClient();
        var done = await SignIn(client, "g-1", "Asha Rao", "asha@example.com", "/contacts?x=1");

        Assert.Equal("/contacts?x=1", done.Headers.Location!.OriginalString);
        var cookie = Assert.Single(done.Headers.GetValues("Set-Cookie"), c => c.StartsWith("cueresolve="));
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.Contains("expires=", cookie);

        var user = (await Session(client)).User;
        Assert.Equal(("Asha Rao", "asha@example.com"), (user!.Name, user.Email));
    }

    [Fact]
    public async Task Signing_in_again_updates_the_same_user()
    {
        var first = factory.CreateProxiedClient();
        await SignIn(first, "g-2", "Old Name", "old@example.com");
        var second = factory.CreateProxiedClient();
        await SignIn(second, "g-2", "New Name", "new@example.com");

        var user = (await Session(second)).User!;
        Assert.Equal((await Session(first)).User!.Id, user.Id);
        Assert.Equal(("New Name", "new@example.com"), (user.Name, user.Email));
    }

    [Fact]
    public async Task Same_email_on_another_google_account_is_another_user()
    {
        var first = factory.CreateProxiedClient();
        await SignIn(first, "g-3", "A", "shared@example.com");
        var second = factory.CreateProxiedClient();
        await SignIn(second, "g-4", "B", "shared@example.com");

        Assert.NotEqual((await Session(first)).User!.Id, (await Session(second)).User!.Id);
    }

    [Fact]
    public async Task Interrupted_first_sign_in_can_be_finished_later()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.Add(new AppUser { UserName = "google-g-5", NormalizedUserName = "GOOGLE-G-5", SecurityStamp = "x" });
            await db.SaveChangesAsync();
        }

        var client = factory.CreateProxiedClient();
        await SignIn(client, "g-5", "Dev", "dev@example.com");
        Assert.Equal("Dev", (await Session(client)).User!.Name);
    }

    [Fact]
    public async Task Sign_out_ends_the_session()
    {
        var client = factory.CreateProxiedClient();
        await SignIn(client, "g-6", "Asha", "a@example.com");

        var response = await client.PostAsync("/api/auth/sign-out", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await Session(client)).User);
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    public async Task Return_address_cannot_leave_the_site(string returnUrl)
    {
        var done = await SignIn(factory.CreateProxiedClient(), "g-7", "A", "a@example.com", returnUrl);
        Assert.Equal("/", done.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Forged_google_callback_is_refused()
    {
        var client = factory.CreateProxiedClient();
        var response = await client.GetAsync("/api/auth/google/callback?code=x&state=forged");

        Assert.Equal(AuthSetup.FailedUrl, response.Headers.Location!.OriginalString);
        Assert.Null((await Session(client)).User);
    }

    [Theory]
    [InlineData("Sec-Fetch-Site", "same-site")]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    [InlineData("Origin", "https://other.garvitdubey.me")]
    [InlineData(null, null)]
    public async Task Changes_from_other_sites_are_refused(string? header, string? value)
    {
        var client = factory.CreateProxiedClient();
        client.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
        if (header is not null) client.DefaultRequestHeaders.Add(header, value);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/auth/sign-out", null)).StatusCode);
    }

    [Fact]
    public async Task Matching_origin_is_accepted_from_older_browsers()
    {
        var client = factory.CreateProxiedClient();
        client.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
        client.DefaultRequestHeaders.Add("Origin", $"https://{ApiFactory.SiteHost}");

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/sign-out", null)).StatusCode);
    }

    [Fact]
    public async Task Endpoints_need_sign_in_by_default()
    {
        var response = await factory.CreateProxiedClient().GetAsync("/api/anything");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Repeated_sign_in_attempts_are_limited_per_visitor()
    {
        var client = factory.CreateProxiedClient();
        // One more than two full windows, so a window boundary during the test cannot hide the limit.
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= RateLimits.SignInPerMinute * 2; i++)
            statuses.Add((await client.GetAsync("/api/auth/google")).StatusCode);

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        Assert.Equal(HttpStatusCode.Redirect, (await factory.CreateProxiedClient().GetAsync("/api/auth/google")).StatusCode);
    }

    private static async Task<SessionResponse> Session(HttpClient client) =>
        (await client.GetFromJsonAsync<SessionResponse>("/api/auth/session"))!;

    private static async Task<HttpResponseMessage> SignIn(
        HttpClient client, string googleId, string name, string email, string returnUrl = "/")
    {
        var start = await client.GetAsync($"/api/auth/google?returnUrl={Uri.EscapeDataString(returnUrl)}");
        var google = start.Headers.Location!;
        Assert.Equal("accounts.google.com", google.Host);
        var query = HttpUtility.ParseQueryString(google.Query);
        Assert.Equal($"https://{ApiFactory.SiteHost}/api/auth/google/callback", query["redirect_uri"]);

        var code = Uri.EscapeDataString(FakeGoogle.CodeFor(googleId, name, email));
        var callback = await client.GetAsync($"/api/auth/google/callback?code={code}&state={Uri.EscapeDataString(query["state"]!)}");
        return await client.GetAsync(callback.Headers.Location);
    }
}
