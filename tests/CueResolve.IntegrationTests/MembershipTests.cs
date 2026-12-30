using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.IntegrationTests;

/// <summary>Joining through invite links, changing roles and leaving.</summary>
public class MembershipTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Visitor_sees_what_they_are_joining_but_must_sign_in_to_join()
    {
        var admin = await factory.NewUser();
        var token = (await admin.CreateInvite(await admin.CreateOrganization("Asmita"), OrganizationRole.Crew)).Token;
        var visitor = factory.CreateProxiedClient();

        var response = await visitor.PostAsJsonAsync("/api/invites/preview", new { token });
        Assert.Equal(new InvitePreviewResponse("Asmita", OrganizationRole.Crew),
            await response.Content.ReadFromJsonAsync<InvitePreviewResponse>(OrganizationHelpers.Json));
        Assert.Equal(HttpStatusCode.Unauthorized, await visitor.Accept(token));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("used up")]
    [InlineData("unknown")]
    public async Task Dead_links_all_look_the_same(string reason)
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var invite = await admin.CreateInvite(id, OrganizationRole.Cast, maxUses: 1);
        var token = reason == "unknown" ? LinkToken.New() : invite.Token;
        if (reason == "expired")
            await Database(db => db.Invites.IgnoreQueryFilters().Where(i => i.Id == invite.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1))));
        if (reason == "revoked") await admin.DeleteAsync($"/api/orgs/{id}/invites/{invite.Id}");
        if (reason == "used up") await (await factory.NewUser()).Accept(token);

        var client = await factory.NewUser();
        Assert.Equal(HttpStatusCode.NotFound, await client.Preview(token));
        Assert.Equal(HttpStatusCode.NotFound, await client.Accept(token));
        Assert.Empty(await client.Read<List<OrganizationResponse>>("/api/orgs"));
    }

    [Fact]
    public async Task Existing_member_keeps_their_role_and_does_not_use_up_the_link()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var token = (await admin.CreateInvite(id, OrganizationRole.Cast, maxUses: 5)).Token;

        Assert.Equal(HttpStatusCode.OK, await admin.Accept(token));
        Assert.Equal(OrganizationRole.Admin, Assert.Single(await admin.Members(id)).Role);
        Assert.Equal(0, Assert.Single(await Invites(admin, id)).UseCount);
    }

    [Fact]
    public async Task Parallel_joins_cannot_go_past_the_limit()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var token = (await admin.CreateInvite(id, OrganizationRole.Cast, maxUses: 3)).Token;
        var people = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => factory.NewUser()));

        var results = await Task.WhenAll(people.Select(p => p.Accept(token)));

        Assert.Equal(3, results.Count(r => r == HttpStatusCode.OK));
        Assert.Equal(7, results.Count(r => r == HttpStatusCode.NotFound));
        Assert.Equal(4, (await admin.Members(id)).Count);
    }

    [Fact]
    public async Task Double_click_joins_once_and_uses_the_link_once()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var token = (await admin.CreateInvite(id, OrganizationRole.Cast, maxUses: 10)).Token;
        var client = await factory.NewUser();

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.Accept(token)));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r));
        Assert.Equal(2, (await admin.Members(id)).Count);
        Assert.Equal(1, Assert.Single(await Invites(admin, id)).UseCount);
    }

    [Fact]
    public async Task Admin_links_admit_one_person_whatever_was_asked()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        await admin.CreateInvite(id, OrganizationRole.Admin, maxUses: 50);
        Assert.Equal(1, Assert.Single(await Invites(admin, id)).MaxUses);
    }

    [Theory]
    [InlineData("""{"role":"Cast","expiresInDays":7,"maxUses":0}""")]
    [InlineData("""{"role":"Cast","expiresInDays":7,"maxUses":101}""")]
    [InlineData("""{"role":"Cast","expiresInDays":365,"maxUses":5}""")]
    [InlineData("""{"role":"Owner","expiresInDays":7,"maxUses":5}""")]
    [InlineData("""{"role":0,"expiresInDays":7,"maxUses":5}""")]
    [InlineData("""{"expiresInDays":7,"maxUses":5}""")]
    public async Task Bad_invite_settings_are_refused(string body)
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var response = await admin.PostAsync(
            $"/api/orgs/{id}/invites", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_token_itself_is_never_stored()
    {
        var admin = await factory.NewUser();
        var invite = await admin.CreateInvite(await admin.CreateOrganization(), OrganizationRole.Cast);
        var stored = await Database(db => db.Invites.IgnoreQueryFilters().Where(i => i.Id == invite.Id).Select(i => i.TokenHash).SingleAsync());
        Assert.Equal(LinkToken.Hash(invite.Token), stored);
    }

    [Fact]
    public async Task Removed_member_cannot_return_through_an_old_link()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var token = (await admin.CreateInvite(id, OrganizationRole.Cast)).Token;
        var member = await factory.NewUser();
        await member.Accept(token);

        await admin.DeleteAsync($"/api/orgs/{id}/members/{await member.OwnMemberId(id)}");

        Assert.Equal(HttpStatusCode.NotFound, await member.Accept(token));
        Assert.Empty(await Invites(admin, id));
    }

    [Fact]
    public async Task Changing_a_role_revokes_only_the_links_that_person_made()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var manager = await factory.Join(admin, id, OrganizationRole.ProductionManager);
        var theirs = await manager.CreateInvite(id, OrganizationRole.ProductionManager);
        var other = await admin.CreateInvite(id, OrganizationRole.Cast);

        await admin.SetRole(id, await manager.OwnMemberId(id), OrganizationRole.Cast);

        var visitor = factory.CreateProxiedClient();
        Assert.Equal(HttpStatusCode.NotFound, await visitor.Preview(theirs.Token));
        Assert.Equal(HttpStatusCode.OK, await visitor.Preview(other.Token));
    }

    [Fact]
    public async Task Last_admin_cannot_leave_or_step_down()
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        var self = await admin.OwnMemberId(id);
        await factory.Join(admin, id, OrganizationRole.Cast);

        Assert.Equal(HttpStatusCode.Conflict, await admin.SetRole(id, self, OrganizationRole.Cast));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/orgs/{id}/members/{self}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/orgs/{id}/members/me")).StatusCode);

        await factory.Join(admin, id, OrganizationRole.Admin);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/orgs/{id}/members/me")).StatusCode);
    }

    [Fact]
    public async Task Two_admins_leaving_together_cannot_empty_the_organization()
    {
        // Repeated because a race may not show itself every time.
        for (var round = 0; round < 10; round++)
        {
            var first = await factory.NewUser();
            var id = await first.CreateOrganization();
            var second = await factory.Join(first, id, OrganizationRole.Admin);
            var (firstId, secondId) = (await first.OwnMemberId(id), await second.OwnMemberId(id));

            await Task.WhenAll(
                first.SetRole(id, secondId, OrganizationRole.Cast), second.SetRole(id, firstId, OrganizationRole.Cast));

            Assert.Single(await first.Members(id), m => m.Role == OrganizationRole.Admin);
        }
    }

    private static Task<List<InviteResponse>> Invites(HttpClient client, Guid organization) =>
        client.Read<List<InviteResponse>>($"/api/orgs/{organization}/invites");

    private async Task<T> Database<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
