using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Contacts;

namespace CueResolve.IntegrationTests;

public static class ContactHelpers
{
    public static Task<HttpResponseMessage> PostContact(
        this HttpClient client, Guid organization, string name, string? phone = null, string? email = null,
        string[]? tags = null, string? note = null) =>
        client.PostAsJsonAsync($"/api/orgs/{organization}/contacts", new { name, phone, email, tags = tags ?? [], note });

    public static async Task<Guid> CreateContact(
        this HttpClient client, Guid organization, string name, string? phone = null, string? email = null,
        string[]? tags = null, string? note = null)
    {
        var response = await client.PostContact(organization, name, phone, email, tags, note);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContactResponse>(OrganizationHelpers.Json))!.Id;
    }

    public static Task<List<ContactResponse>> Contacts(this HttpClient client, Guid organization) =>
        client.Read<List<ContactResponse>>($"/api/orgs/{organization}/contacts");

    public static async Task<HttpStatusCode> Merge(this HttpClient client, Guid organization, Guid kept, Guid duplicate) =>
        (await client.PostAsJsonAsync($"/api/orgs/{organization}/contacts/{kept}/merge", new { duplicateId = duplicate })).StatusCode;

    public static Task<HttpResponseMessage> Import(this HttpClient client, Guid organization, string csv, bool preview = false) =>
        client.PostAsJsonAsync($"/api/orgs/{organization}/contacts/import{(preview ? "/preview" : "")}", new { csv });

    public static async Task<ImportPreviewResponse> PreviewImport(this HttpClient client, Guid organization, string csv)
    {
        var response = await client.Import(organization, csv, preview: true);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportPreviewResponse>(OrganizationHelpers.Json))!;
    }

    public static async Task<int> ImportedCount(this HttpClient client, Guid organization, string csv)
    {
        var response = await client.Import(organization, csv);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportResponse>(OrganizationHelpers.Json))!.Imported;
    }
}
