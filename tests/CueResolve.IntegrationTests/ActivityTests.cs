using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;
using static CueResolve.Domain.Activity.ActivityAction;
using static CueResolve.Domain.Organizations.OrganizationRole;

namespace CueResolve.IntegrationTests;

public class ActivityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private record Seen(string Actor, ActivityAction Action, string? Subject = null,
        OrganizationRole? Role = null, OrganizationRole? PreviousRole = null, int? Count = null);

    [Fact]
    public async Task Member_and_invite_changes_leave_one_entry_each()
    {
        var asha = await factory.NewUser("Asha");
        var id = await asha.CreateOrganization();
        var ravi = await factory.Join(asha, id, Cast, "Ravi");
        var raviId = await ravi.OwnMemberId(id);
        await asha.SetRole(id, raviId, ProductionManager);
        var invite = await ravi.CreateInvite(id, Crew);
        await ravi.DeleteAsync($"/api/orgs/{id}/invites/{invite.Id}");
        await asha.DeleteAsync($"/api/orgs/{id}/members/{raviId}");
        var meera = await factory.Join(asha, id, Crew, "Meera");
        await meera.DeleteAsync($"/api/orgs/{id}/members/me");

        Assert.Equal(
        [
            new("Asha", OrganizationCreated),
            new("Asha", InviteCreated, Role: Cast),
            new("Ravi", MemberJoined, Role: Cast),
            new("Asha", RoleChanged, "Ravi", ProductionManager, Cast),
            new("Ravi", InviteCreated, Role: Crew),
            new("Ravi", InviteRevoked, Role: Crew),
            new("Asha", MemberRemoved, "Ravi"),
            new("Asha", InviteCreated, Role: Crew),
            new("Meera", MemberJoined, Role: Crew),
            new("Meera", MemberLeft),
        ], await Log(asha, id));
    }

    [Fact]
    public async Task Contact_changes_leave_one_entry_each_without_private_details()
    {
        var asha = await factory.NewUser("Asha");
        var id = await asha.CreateOrganization();
        var ravi = await asha.CreateContact(id, "Ravi", "98765 43210", "ravi@example.com", ["lights"], "Owes a deposit");
        await asha.PutAsJsonAsync($"/api/orgs/{id}/contacts/{ravi}", Details("Ravi K"));
        var again = await asha.CreateContact(id, "Ravi again");
        await asha.Merge(id, ravi, again);
        var invite = await asha.CreateInvite(id, Cast, contactId: ravi);
        await asha.DeleteAsync($"/api/orgs/{id}/invites/{invite.Id}");
        await asha.DeleteAsync($"/api/orgs/{id}/contacts/{ravi}");
        await asha.ImportedCount(id, "Name,Phone\nMeera,98765 43211\nKabir,");

        Assert.Equal(
        [
            new("Asha", OrganizationCreated),
            new("Asha", ContactAdded, "Ravi"),
            new("Asha", ContactChanged, "Ravi K"),
            new("Asha", ContactAdded, "Ravi again"),
            new("Asha", ContactsMerged, "Ravi K"),
            new("Asha", InviteCreated, "Ravi K", Cast),
            new("Asha", InviteRevoked, "Ravi K", Cast),
            new("Asha", ContactDeleted, "Ravi K"),
            new("Asha", ContactsImported, Count: 2),
        ], await Log(asha, id));

        var raw = await asha.GetStringAsync($"/api/orgs/{id}/activity");
        Assert.All(["98765", "@", "deposit", "lights", invite.Token], secret => Assert.DoesNotContain(secret, raw));
    }

    [Fact]
    public async Task Refused_and_repeated_actions_leave_no_entry()
    {
        var asha = await factory.NewUser("Asha");
        var id = await asha.CreateOrganization();
        var ownId = await asha.OwnMemberId(id);
        var ravi = await asha.CreateContact(id, "Ravi", "98765 43210", tags: ["lights"], note: "Hello");
        var invite = await asha.CreateInvite(id, Cast);
        var meera = await factory.NewUser("Meera");
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => meera.Accept(invite.Token)));
        await meera.Accept(invite.Token);
        await asha.DeleteAsync($"/api/orgs/{id}/invites/{invite.Id}");
        var expected = await Log(asha, id);
        Assert.Equal(5, expected.Count); // Created, contact, invite, one join, one revoke.

        async Task Refused(HttpStatusCode status, Task<HttpResponseMessage> action) =>
            Assert.Equal(status, (await action).StatusCode);

        await Refused(HttpStatusCode.NoContent, asha.DeleteAsync($"/api/orgs/{id}/invites/{invite.Id}"));
        await Refused(HttpStatusCode.NotFound, asha.DeleteAsync($"/api/orgs/{id}/invites/{Guid.NewGuid()}"));
        await Refused(HttpStatusCode.NoContent, asha.PatchAsJsonAsync($"/api/orgs/{id}/members/{ownId}", new { role = "Admin" }));
        await Refused(HttpStatusCode.Conflict, asha.PatchAsJsonAsync($"/api/orgs/{id}/members/{ownId}", new { role = "Cast" }));
        await Refused(HttpStatusCode.Conflict, asha.DeleteAsync($"/api/orgs/{id}/members/me"));
        await Refused(HttpStatusCode.NoContent, asha.PutAsJsonAsync(
            $"/api/orgs/{id}/contacts/{ravi}", Details("Ravi", "9876543210", ["lights"], "Hello")));
        await Refused(HttpStatusCode.BadRequest, asha.PutAsJsonAsync($"/api/orgs/{id}/contacts/{ravi}", Details("Ravi", "12")));
        await Refused(HttpStatusCode.OK, asha.Import(id, "Name,Phone\nRavi,9876543210"));
        await Refused(HttpStatusCode.OK, asha.Import(id, "Name\nKabir", preview: true));
        await Refused(HttpStatusCode.Forbidden, meera.PostContact(id, "Kabir"));

        Assert.Equal(expected, await Log(asha, id));
    }

    [Fact]
    public async Task Paging_returns_every_entry_once_newest_first()
    {
        var asha = await factory.NewUser("Asha");
        var id = await asha.CreateOrganization();
        for (var i = 1; i < ActivityEndpoints.PageSize * 2; i++) await asha.CreateContact(id, $"{i}");

        var first = await Page(asha, id);
        var second = await Page(asha, id, first.Entries[^1].Id);
        Assert.Equal((ActivityEndpoints.PageSize, true), (first.Entries.Count, first.HasMore));
        Assert.Equal((ActivityEndpoints.PageSize, false), (second.Entries.Count, second.HasMore));
        Assert.Equal(
            Enumerable.Range(1, ActivityEndpoints.PageSize * 2 - 1).Reverse().Select(i => $"{i}").Append(null),
            first.Entries.Concat(second.Entries).Select(e => e.Subject));
    }

    [Fact]
    public async Task Entries_expire_after_a_year()
    {
        var asha = await factory.NewUser("Asha");
        Guid[] ids = [await asha.CreateOrganization(), await asha.CreateOrganization()];
        foreach (var id in ids)
        {
            await InOrganization(id, async db =>
            {
                var actor = await db.OrganizationMembers.Select(m => m.UserId).SingleAsync();
                foreach (var (name, days) in new[] { ("old", 367), ("recent", 360) })
                {
                    var at = DateTimeOffset.UtcNow.AddDays(-days);
                    db.Add(new ActivityEntry
                    {
                        Id = Guid.CreateVersion7(at),
                        At = at,
                        ActorUserId = actor,
                        Action = ContactAdded,
                        Subject = name,
                    });
                }
                await db.SaveChangesAsync();
            });
            Assert.Equal([new("Asha", ContactAdded, "recent"), new("Asha", OrganizationCreated)], await Log(asha, id));
        }

        // The API runs this at startup, outside any organization.
        using (var scope = factory.Services.CreateScope())
            await ActivityLog.DeleteExpired(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        foreach (var id in ids)
            await InOrganization(id, async db => Assert.Equal(
                [null, "recent"], await db.ActivityEntries.Select(e => e.Subject).OrderBy(s => s != null).ToListAsync()));
    }

    [Theory]
    [InlineData(Admin, true, true)]
    [InlineData(ProductionManager, true, true)]
    [InlineData(StageManager, true, false)]
    [InlineData(BoxOffice, false, false)]
    [InlineData(Cast, false, false)]
    [InlineData(Crew, false, false)]
    public async Task Overview_counts_only_what_the_role_may_see(OrganizationRole role, bool seesContacts, bool seesInvites)
    {
        var admin = await factory.NewUser();
        var id = await admin.CreateOrganization();
        await admin.CreateContact(id, "Ravi", "98765 43210");
        var client = await factory.Join(admin, id, role); // Admin links are used up by one person.
        await admin.CreateInvite(id, Crew);

        var invites = role == Admin ? 1 : 2;
        Assert.Equal(
            new OverviewResponse("Asia/Kolkata", 2, seesContacts ? 3 : null, seesContacts ? 1 : null, seesInvites ? invites : null, 0, false),
            await client.Read<OverviewResponse>($"/api/orgs/{id}/overview"));
    }

    [Fact]
    public async Task Overview_knows_when_your_own_phone_is_recorded()
    {
        var asha = await factory.NewUser("Asha");
        var id = await asha.CreateOrganization();
        var own = Assert.Single(await asha.Contacts(id));
        await asha.PutAsJsonAsync($"/api/orgs/{id}/contacts/{own.Id}", Details("Asha", "98765 43210"));
        Assert.True((await asha.Read<OverviewResponse>($"/api/orgs/{id}/overview")).HasOwnPhone);
    }

    private static object Details(string name, string? phone = null, string[]? tags = null, string? note = null) =>
        new { name, phone, email = (string?)null, tags = tags ?? [], note };

    private static Task<ActivityPageResponse> Page(HttpClient client, Guid organization, Guid? before = null) =>
        client.Read<ActivityPageResponse>($"/api/orgs/{organization}/activity{(before is null ? "" : $"?before={before}")}");

    /// <summary>The first page, oldest first.</summary>
    private static async Task<List<Seen>> Log(HttpClient client, Guid organization) =>
        (await Page(client, organization)).Entries.Reverse()
            .Select(e => new Seen(e.Actor, e.Action, e.Subject, e.Role, e.PreviousRole, e.Count)).ToList();

    private async Task InOrganization(Guid id, Func<AppDbContext, Task> work)
    {
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Enter(id);
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
