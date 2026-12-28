using System.Net.Http.Json;
using System.Web;
using CueResolve.Api.Auth;

namespace CueResolve.IntegrationTests;

public static class TestSignIn
{
    public static async Task<SessionResponse> Session(HttpClient client) =>
        (await client.GetFromJsonAsync<SessionResponse>("/api/auth/session"))!;

    /// <summary>Goes through the whole Google flow and returns the response that ends it.</summary>
    public static async Task<HttpResponseMessage> SignIn(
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

    /// <summary>A new person with their own browser and Google account.</summary>
    public static async Task<HttpClient> NewUser(
        this ApiFactory factory, string name = "Someone", string? email = null, bool emailVerified = true)
    {
        var client = factory.CreateProxiedClient();
        var id = (emailVerified ? "" : "unverified") + Guid.NewGuid().ToString("N");
        await SignIn(client, id, name, email ?? $"{id}@example.com");
        return client;
    }
}
