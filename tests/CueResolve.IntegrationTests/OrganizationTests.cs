using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.IntegrationTests;

/// <summary>Who can reach what: isolation between organizations, and roles inside one.</summary>
public class OrganizationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Creator_becomes_admin_and_sees_only_their_organizations()
    {
        var asha = await factory.NewUser();
        var id = await asha.CreateOrganization("  Asmita  ");
        await (await factory.NewUser()).CreateOrganization("Other");

        Assert.Equal([new OrganizationResponse(id, "Asmita", OrganizationRole.Admin, "Asia/Kolkata")],
            await asha.Read<List<OrganizationResponse>>("/api/orgs"));
    }

    [Theory]
    [InlineData("""{"name":"   "}""")]
    [InlineData("""{"name":null}""")]
    [InlineData("""{}""")]
    public async Task Name_is_required(string body)
    {
        var response = await (await factory.NewUser()).PostAsync("/api/orgs", Json(body));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Name_length_is_limited()
    {
        var response = await (await factory.NewUser()).PostAsJsonAsync("/api/orgs", new { name = new string('x', 101) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task One_person_can_administer_a_limited_number()
    {
        var client = await factory.NewUser();
        for (var i = 0; i < OrganizationEndpoints.MaxAdministered; i++) await client.CreateOrganization();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/orgs", new { name = "x" })).StatusCode);
    }

    /// <summary>Finds the endpoints itself, so ones added later are covered without touching this test.</summary>
    [Fact]
    public async Task No_organization_endpoint_opens_for_another_organization()
    {
        var owner = await factory.NewUser();
        var organization = await owner.CreateOrganization();
        var outsider = await factory.NewUser();
        await outsider.CreateOrganization();
        var visitor = factory.CreateProxiedClient();

        var endpoints = OrganizationEndpointList();
        Assert.True(endpoints.Count >= 17, $"Only found {endpoints.Count} endpoints.");
        foreach (var (method, pattern) in endpoints)
        {
            var url = Fill(pattern, organization);
            Assert.Equal((url, HttpStatusCode.Forbidden), (url, await Send(outsider, method, url)));
            Assert.Equal((url, HttpStatusCode.Unauthorized), (url, await Send(visitor, method, url)));
            // Someone else's organization and one that does not exist look the same.
            Assert.Equal(HttpStatusCode.Forbidden, await Send(outsider, method, Fill(pattern, Guid.NewGuid())));
        }

        Assert.Equal(OrganizationRole.Admin, Assert.Single(await owner.Members(organization)).Role);
    }

    [Fact]
    public async Task Ids_from_another_organization_are_not_found()
    {
        var victim = await factory.NewUser();
        var theirs = await victim.CreateOrganization();
        var member = await victim.OwnMemberId(theirs);
        var invite = await victim.CreateInvite(theirs, OrganizationRole.Cast);
        var attacker = await factory.NewUser();
        var own = await attacker.CreateOrganization();

        Assert.Equal(HttpStatusCode.NotFound, await attacker.SetRole(own, member, OrganizationRole.Cast));
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.DeleteAsync($"/api/orgs/{own}/members/{member}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.DeleteAsync($"/api/orgs/{own}/invites/{invite.Id}")).StatusCode);

        Assert.Equal(OrganizationRole.Admin, Assert.Single(await victim.Members(theirs)).Role);
        Assert.Equal(HttpStatusCode.OK, await attacker.Preview(invite.Token));
    }

    [Theory]
    [InlineData(OrganizationRole.Admin, true, true, true)]
    [InlineData(OrganizationRole.ProductionManager, true, false, false)]
    [InlineData(OrganizationRole.StageManager, false, false, false)]
    [InlineData(OrganizationRole.BoxOffice, false, false, false)]
    [InlineData(OrganizationRole.Cast, false, false, false)]
    [InlineData(OrganizationRole.Crew, false, false, false)]
    public async Task Each_role_can_do_only_its_own_actions(
        OrganizationRole role, bool managesInvites, bool invitesAdmins, bool managesMembers)
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var client = await factory.Join(admin, id, role);
        var target = await factory.Join(admin, id, OrganizationRole.Crew);
        var targetId = await target.OwnMemberId(id);
        var invite = await admin.CreateInvite(id, OrganizationRole.Cast);

        var members = await client.Members(id);
        Assert.Equal(3, members.Count);
        Assert.All(members, m => Assert.Equal(managesInvites, m.Email is not null));

        async Task Check(bool allowed, HttpStatusCode success, HttpMethod method, string path, object? body = null) =>
            Assert.Equal((path, allowed ? success : HttpStatusCode.Forbidden),
                (path, await Send(client, method, $"/api/orgs/{id}{path}", body)));

        async Task CheckContacts()
        {
            var isStageManager = role == OrganizationRole.StageManager;
            var person = await admin.CreateContact(id, "Ravi");
            var other = await admin.CreateContact(id, "Ravi again");
            var details = new { name = "Ravi K", phone = (string?)null, email = (string?)null, tags = Array.Empty<string>(), note = (string?)null };
            await Check(true, HttpStatusCode.OK, HttpMethod.Get, "/contacts/me");
            await Check(managesInvites || isStageManager, HttpStatusCode.OK, HttpMethod.Get, "/contacts");
            await Check(managesInvites, HttpStatusCode.Created, HttpMethod.Post, "/contacts", details);
            await Check(managesInvites, HttpStatusCode.NoContent, HttpMethod.Put, $"/contacts/{person}", details);
            await Check(managesInvites, HttpStatusCode.NoContent, HttpMethod.Post, $"/contacts/{person}/merge", new { duplicateId = other });
            await Check(managesInvites, HttpStatusCode.OK, HttpMethod.Post, "/contacts/import/preview", new { csv = "Name\nMeera" });
            await Check(managesInvites, HttpStatusCode.OK, HttpMethod.Post, "/contacts/import", new { csv = "Name\nMeera" });
            await Check(managesInvites, HttpStatusCode.NoContent, HttpMethod.Delete, $"/contacts/{person}");
        }

        object Invite(OrganizationRole invited) => new { role = invited.ToString(), expiresInDays = 7, maxUses = 5 };
        await Check(true, HttpStatusCode.OK, HttpMethod.Get, "/overview");
        await Check(managesInvites, HttpStatusCode.OK, HttpMethod.Get, "/activity");
        await Check(managesInvites, HttpStatusCode.OK, HttpMethod.Get, "/invites");
        await Check(managesInvites, HttpStatusCode.Created, HttpMethod.Post, "/invites", Invite(OrganizationRole.Cast));
        await Check(invitesAdmins, HttpStatusCode.Created, HttpMethod.Post, "/invites", Invite(OrganizationRole.Admin));
        await Check(managesInvites, HttpStatusCode.NoContent, HttpMethod.Delete, $"/invites/{invite.Id}");
        await Check(managesMembers, HttpStatusCode.NoContent, HttpMethod.Patch, $"/members/{targetId}", new { role = "Cast" });
        await Check(managesMembers, HttpStatusCode.NoContent, HttpMethod.Delete, $"/members/{targetId}");
        await CheckContacts();
        await Check(true, HttpStatusCode.NoContent, HttpMethod.Delete, "/members/me");
        Assert.Equal(HttpStatusCode.Forbidden, await Send(client, HttpMethod.Get, $"/api/orgs/{id}/members"));
    }

    [Fact]
    public async Task A_changed_role_applies_at_once()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var manager = await factory.Join(admin, id, OrganizationRole.ProductionManager);
        Assert.Equal(HttpStatusCode.OK, await Send(manager, HttpMethod.Get, $"/api/orgs/{id}/invites"));

        await admin.SetRole(id, await manager.OwnMemberId(id), OrganizationRole.Cast);
        Assert.Equal(HttpStatusCode.Forbidden, await Send(manager, HttpMethod.Get, $"/api/orgs/{id}/invites"));
    }

    [Fact]
    public void Every_type_with_an_organization_is_filtered()
    {
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<AppDbContext>().Model;
        var types = model.GetEntityTypes()
            .Where(t => t.ClrType == typeof(Organization) || t.FindProperty("OrganizationId") is not null).ToList();

        Assert.True(types.Count >= 3);
        Assert.All(types, t => Assert.NotNull(t.FindDeclaredQueryFilter(AppDbContext.TenantFilter)));
    }

    [Fact]
    public async Task Without_an_organization_nothing_is_visible_or_writable()
    {
        var id = await (await factory.NewUser()).CreateOrganization();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.False(await db.Organizations.AnyAsync());
        Assert.False(await db.OrganizationMembers.AnyAsync());

        var userId = await db.Users.Select(u => u.Id).FirstAsync();
        db.Add(new OrganizationMember { OrganizationId = id, UserId = userId, Role = OrganizationRole.Admin });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData("add")]
    [InlineData("change")]
    [InlineData("move")]
    [InlineData("delete")]
    public async Task Saving_another_organizations_data_fails(string action)
    {
        var client = await factory.NewUser();
        var own = await client.CreateOrganization();
        var other = await client.CreateOrganization();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Enter(own);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var foreign = await db.OrganizationMembers.IgnoreQueryFilters().SingleAsync(m => m.OrganizationId == other);

        if (action == "add")
            db.Add(new OrganizationMember { OrganizationId = other, UserId = foreign.UserId, Role = OrganizationRole.Cast });
        if (action == "change") foreign.Role = OrganizationRole.Cast;
        if (action == "move") foreign.OrganizationId = own;
        if (action == "delete") db.Remove(foreign);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("another organization", error.Message);
    }

    private List<(string Method, string Pattern)> OrganizationEndpointList() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.GetParameter(OrganizationPolicies.RouteKey) is not null)
            .SelectMany(e => e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
                .Select(method => (method, e.RoutePattern.RawText!)))
            .ToList();

    private static string Fill(string pattern, Guid organization) =>
        Regex.Replace(pattern, @"\{(\w+)[^}]*\}", match =>
            (match.Groups[1].Value == OrganizationPolicies.RouteKey ? organization : Guid.NewGuid()).ToString());

    private static async Task<HttpStatusCode> Send(HttpClient client, HttpMethod method, string url, object? body = null) =>
        (await client.SendAsync(new HttpRequestMessage(method, url)
        {
            Content = body is null ? null : JsonContent.Create(body),
        })).StatusCode;

    private static Task<HttpStatusCode> Send(HttpClient client, string method, string url) =>
        Send(client, new HttpMethod(method), url);

    private static StringContent Json(string body) => new(body, System.Text.Encoding.UTF8, "application/json");
}
