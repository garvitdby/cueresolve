using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Organizations;

namespace CueResolve.IntegrationTests;

public static class OrganizationHelpers
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static async Task<T> Read<T>(this HttpClient client, string url) =>
        (await client.GetFromJsonAsync<T>(url, Json))!;

    public static async Task<Guid> CreateOrganization(this HttpClient client, string name = "Asmita")
    {
        var response = await client.PostAsJsonAsync("/api/orgs", new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrganizationResponse>(Json))!.Id;
    }

    public static Task<List<MemberResponse>> Members(this HttpClient client, Guid organization) =>
        client.Read<List<MemberResponse>>($"/api/orgs/{organization}/members");

    public static async Task<Guid> OwnMemberId(this HttpClient client, Guid organization) =>
        (await client.Members(organization)).Single(m => m.IsYou).Id;

    public static async Task<CreatedInviteResponse> CreateInvite(
        this HttpClient client, Guid organization, OrganizationRole role, int maxUses = 25, Guid? contactId = null)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/orgs/{organization}/invites", new { role = role.ToString(), expiresInDays = 7, maxUses, contactId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedInviteResponse>(Json))!;
    }

    public static async Task<HttpStatusCode> Accept(this HttpClient client, string token) =>
        (await client.PostAsJsonAsync("/api/invites/accept", new { token })).StatusCode;

    public static async Task<HttpStatusCode> Preview(this HttpClient client, string token) =>
        (await client.PostAsJsonAsync("/api/invites/preview", new { token })).StatusCode;

    public static async Task<HttpStatusCode> SetRole(this HttpClient client, Guid organization, Guid member, OrganizationRole role) =>
        (await client.PatchAsJsonAsync($"/api/orgs/{organization}/members/{member}", new { role = role.ToString() })).StatusCode;

    /// <summary>Joins through a real invite, as everyone but the first admin does.</summary>
    public static async Task<HttpClient> Join(
        this ApiFactory factory, HttpClient admin, Guid organization, OrganizationRole role, string name = "Member")
    {
        var client = await factory.NewUser(name);
        Assert.Equal(HttpStatusCode.OK, await client.Accept((await admin.CreateInvite(organization, role)).Token));
        return client;
    }
}
