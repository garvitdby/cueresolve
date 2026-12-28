using System.Net;
using System.Net.Http.Json;
using System.Web;

namespace CueResolve.IntegrationTests;

/// <summary>Stands in for Google's token and profile endpoints. The rest of the sign-in flow is the real one.</summary>
public class FakeGoogle : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = request.Method == HttpMethod.Post
                ? JsonContent.Create(new { access_token = CodeFrom(request), token_type = "Bearer", expires_in = 3600 })
                : JsonContent.Create(ProfileFrom(request.Headers.Authorization!.Parameter!)),
        });

    /// <summary>The authorization code carries the profile, so tests can sign in as anyone.</summary>
    public static string CodeFor(string googleId, string name, string email) => $"{googleId}|{name}|{email}";

    private static string CodeFrom(HttpRequestMessage request) =>
        HttpUtility.ParseQueryString(request.Content!.ReadAsStringAsync().Result)["code"]!;

    private static object ProfileFrom(string code)
    {
        var parts = code.Split('|');
        return new { sub = parts[0], name = parts[1], email = parts[2], email_verified = !parts[0].StartsWith("unverified") };
    }
}
