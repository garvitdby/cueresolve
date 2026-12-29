using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Api.Productions;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.IntegrationTests;

public class ProductionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Production_is_created_changed_and_deleted()
    {
        var (admin, id) = await Group();
        var production = await Create(admin, id, "  अंधा   युग ", "2027-01-10", "2027-01-12");
        Assert.Equal(
            new ProductionResponse(production, "अंधा युग", null, ProductionStatus.Planning, new(2027, 1, 10), new(2027, 1, 12), 0, false),
            Assert.Single(await List(admin, id)));
        Assert.Equal(1, (await admin.Read<OverviewResponse>($"/api/orgs/{id}/overview")).Productions);

        var response = await admin.PutAsJsonAsync(Url(id, production),
            new { title = "Andha Yug", description = " Five acts ", status = "Running", opensOn = "2027-01-10", closesOn = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            new ProductionResponse(production, "Andha Yug", "Five acts", ProductionStatus.Running, new(2027, 1, 10), null, 0, false),
            (await Detail(admin, id, production)).Production);

        await AddToTeam(admin, id, production, await admin.CreateContact(id, "Ravi"));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(Url(id, production))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(Url(id, production))).StatusCode);
        Assert.Empty(await List(admin, id));
        Assert.Contains(await admin.Contacts(id), c => c.Name == "Ravi");
    }

    [Theory]
    [InlineData("   ", "Planning", null, null)]
    [InlineData(null, "Planning", null, null)]
    [InlineData("Hamlet", "Someday", null, null)]
    [InlineData("Hamlet", "Planning", "2027-02-30", null)]
    [InlineData("Hamlet", "Planning", "2027-01-10", "2027-01-09")]
    public async Task Invalid_details_are_refused(string? title, string status, string? opensOn, string? closesOn)
    {
        var (admin, id) = await Group();
        var body = new { title, description = (string?)null, status, opensOn, closesOn };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/orgs/{id}/productions", body)).StatusCode);
        var production = await Create(admin, id);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(Url(id, production), body)).StatusCode);
        Assert.Equal("Hamlet", Assert.Single(await List(admin, id)).Title);
    }

    [Fact]
    public async Task Lengths_are_limited()
    {
        var (admin, id) = await Group();
        var production = await Create(admin, id);
        async Task<HttpStatusCode> Post(string title, string description) => (await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
            new { title, description, status = "Planning", opensOn = (string?)null, closesOn = (string?)null })).StatusCode;

        Assert.Equal(HttpStatusCode.Created, await Post(new('x', 200), new('x', 2000)));
        Assert.Equal(HttpStatusCode.BadRequest, await Post(new('x', 201), ""));
        Assert.Equal(HttpStatusCode.BadRequest, await Post("x", new('x', 2001)));
        var ravi = await admin.CreateContact(id, "Ravi");
        Assert.Equal(HttpStatusCode.BadRequest, await Add(admin, id, production, ravi, jobTitle: new('x', 101)));
        Assert.Equal(HttpStatusCode.NoContent, await Add(admin, id, production, ravi, jobTitle: new('x', 100)));
    }

    [Theory]
    [InlineData(OrganizationRole.Admin, true, true)]
    [InlineData(OrganizationRole.ProductionManager, true, true)]
    [InlineData(OrganizationRole.StageManager, false, true)]
    [InlineData(OrganizationRole.BoxOffice, false, false)]
    [InlineData(OrganizationRole.Cast, false, false)]
    [InlineData(OrganizationRole.Crew, false, false)]
    public async Task Each_role_can_do_only_its_own_actions(OrganizationRole role, bool managesProductions, bool managesTeams)
    {
        var (admin, id) = await Group();
        var client = await factory.Join(admin, id, role);
        var production = await Create(admin, id);
        var ravi = await admin.CreateContact(id, "Ravi", "98765 43210", "ravi@example.com", ["secret-tag"], "secret-note");
        var entry = await AddToTeam(admin, id, production, ravi);

        async Task Check(bool allowed, HttpStatusCode success, HttpMethod method, string url, object? body = null)
        {
            var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
            Assert.Equal((url, allowed ? success : HttpStatusCode.Forbidden), (url, (await client.SendAsync(request)).StatusCode));
        }

        var details = new { title = "Macbeth", description = (string?)null, status = "Running", opensOn = (string?)null, closesOn = (string?)null };
        await Check(true, HttpStatusCode.OK, HttpMethod.Get, $"/api/orgs/{id}/productions");
        await Check(true, HttpStatusCode.OK, HttpMethod.Get, Url(id, production));
        foreach (var url in new[] { $"/api/orgs/{id}/productions", Url(id, production) })
        {
            var raw = await client.GetStringAsync(url);
            Assert.All(["98765", "@", "secret"], secret => Assert.DoesNotContain(secret, raw));
            // Schedulers need the ID of the people they call to an event. They can also list contacts.
            Assert.Equal(managesTeams && url == Url(id, production), raw.Contains(ravi.ToString()));
        }
        await Check(managesTeams, HttpStatusCode.NoContent, HttpMethod.Post, $"{Url(id, production)}/team",
            new { contactId = ravi, department = "Lights", jobTitle = (string?)null });
        await Check(managesTeams, HttpStatusCode.NoContent, HttpMethod.Put, $"{Url(id, production)}/team/{entry}",
            new { department = "Sound", jobTitle = (string?)null });
        await Check(managesTeams, HttpStatusCode.NoContent, HttpMethod.Delete, $"{Url(id, production)}/team/{entry}");
        await Check(managesProductions, HttpStatusCode.Created, HttpMethod.Post, $"/api/orgs/{id}/productions", details);
        await Check(managesProductions, HttpStatusCode.NoContent, HttpMethod.Put, Url(id, production), details);
        await Check(managesProductions, HttpStatusCode.NoContent, HttpMethod.Delete, Url(id, production));
    }

    [Fact]
    public async Task Ids_from_another_organization_are_not_found()
    {
        var (victim, theirs) = await Group();
        var production = await Create(victim, theirs);
        var contact = await victim.CreateContact(theirs, "Ravi");
        var entry = await AddToTeam(victim, theirs, production, contact);
        var (attacker, own) = await Group();
        var ownProduction = await Create(attacker, own);
        var ownContact = await attacker.CreateContact(own, "Meera");

        var details = new { title = "Mine", description = (string?)null, status = "Running", opensOn = (string?)null, closesOn = (string?)null };
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.GetAsync(Url(own, production))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.PutAsJsonAsync(Url(own, production), details)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.DeleteAsync(Url(own, production))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await Add(attacker, own, production, ownContact));
        Assert.Equal(HttpStatusCode.NotFound, await Add(attacker, own, ownProduction, contact));
        foreach (var target in new[] { production, ownProduction })
        {
            Assert.Equal(HttpStatusCode.NotFound, await Change(attacker, own, target, entry, Department.Sound));
            Assert.Equal(HttpStatusCode.NotFound, (await attacker.DeleteAsync($"{Url(own, target)}/team/{entry}")).StatusCode);
        }

        var detail = await Detail(victim, theirs, production);
        Assert.Equal("Hamlet", detail.Production.Title);
        Assert.Equal((entry, Department.Cast), (Assert.Single(detail.Team).Id, detail.Team[0].Department));
        Assert.Empty((await Detail(attacker, own, ownProduction)).Team);
    }

    [Fact]
    public async Task An_entry_is_only_found_in_its_own_production()
    {
        var (admin, id) = await Group();
        var production = await Create(admin, id);
        var other = await Create(admin, id, "Macbeth");
        var entry = await AddToTeam(admin, id, production, await admin.CreateContact(id, "Ravi"));
        Assert.Equal(HttpStatusCode.NotFound, await Change(admin, id, other, entry, Department.Sound));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{Url(id, other)}/team/{entry}")).StatusCode);
    }

    [Fact]
    public async Task A_person_is_in_each_department_once()
    {
        var (admin, id) = await Group();
        var production = await Create(admin, id);
        var ravi = await admin.CreateContact(id, "Ravi");

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Add(admin, id, production, ravi, jobTitle: " Hamlet ")));
        Assert.Single(results, HttpStatusCode.NoContent);
        Assert.Equal(4, results.Count(r => r == HttpStatusCode.Conflict));
        Assert.Equal(HttpStatusCode.NoContent, await Add(admin, id, production, ravi, Department.Lights));

        var detail = await Detail(admin, id, production);
        Assert.Equal((2, 1), (detail.Team.Count, detail.Production.TeamSize));
        Assert.Equal("Hamlet", detail.Team.Single(e => e.Department == Department.Cast).JobTitle);

        var lights = detail.Team.Single(e => e.Department == Department.Lights).Id;
        Assert.Equal(HttpStatusCode.Conflict, await Change(admin, id, production, lights, Department.Cast));
        Assert.Equal(HttpStatusCode.NoContent, await Change(admin, id, production, lights, Department.Sound));
        Assert.Equal([Department.Cast, Department.Sound],
            (await Detail(admin, id, production)).Team.Select(e => e.Department).Order());
    }

    [Fact]
    public async Task Merging_contacts_moves_their_team_entries()
    {
        var (admin, id) = await Group();
        var production = await Create(admin, id);
        var other = await Create(admin, id, "Macbeth");
        var kept = await admin.CreateContact(id, "Ravi");
        var duplicate = await admin.CreateContact(id, "Ravi again");
        await Add(admin, id, production, kept, jobTitle: "Kept");
        await Add(admin, id, production, duplicate, jobTitle: "Lost");
        await Add(admin, id, production, duplicate, Department.Lights);
        await Add(admin, id, other, duplicate);

        Assert.Equal(HttpStatusCode.NoContent, await admin.Merge(id, kept, duplicate));
        var team = (await Detail(admin, id, production)).Team;
        Assert.Equal([(Department.Cast, "Kept"), (Department.Lights, null)],
            team.OrderBy(e => e.Department).Select(e => (e.Department, e.JobTitle)));
        Assert.All(team, e => Assert.Equal("Ravi", e.Name));
        Assert.Equal("Ravi", Assert.Single((await Detail(admin, id, other)).Team).Name);
    }

    [Fact]
    public async Task Deleting_a_contact_empties_their_place_but_leaving_does_not()
    {
        var (admin, id) = await Group();
        var production = await Create(admin, id);
        var ravi = await admin.CreateContact(id, "Ravi");
        await Add(admin, id, production, ravi);
        var meera = await factory.Join(admin, id, OrganizationRole.Cast, "Meera");
        await Add(admin, id, production, (await admin.Contacts(id)).Single(c => c.Name == "Meera").Id);

        Assert.True(Assert.Single(await List(meera, id)).IsYours);
        Assert.False(Assert.Single(await List(admin, id)).IsYours);
        Assert.Equal([("Meera", true), ("Ravi", false)], (await Detail(meera, id, production)).Team.Select(e => (e.Name, e.IsYou)));

        await admin.DeleteAsync($"/api/orgs/{id}/contacts/{ravi}");
        await meera.DeleteAsync($"/api/orgs/{id}/members/me");
        Assert.Equal("Meera", Assert.Single((await Detail(admin, id, production)).Team).Name);
    }

    [Fact]
    public async Task Changes_leave_one_activity_entry_each()
    {
        var (admin, id) = await Group();
        var ravi = await admin.CreateContact(id, "Ravi");
        var production = await Create(admin, id);
        var entry = await AddToTeam(admin, id, production, ravi);
        await Add(admin, id, production, ravi); // Refused: already there.
        await Change(admin, id, production, entry, Department.Cast); // Nothing changes.
        await Change(admin, id, production, entry, Department.Sound);
        await admin.DeleteAsync($"{Url(id, production)}/team/{entry}");
        await admin.DeleteAsync($"{Url(id, production)}/team/{entry}");
        foreach (var title in new[] { "Hamlet", "Macbeth" }) // The first changes nothing.
            await admin.PutAsJsonAsync(Url(id, production),
                new { title, description = " ", status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
        await admin.DeleteAsync(Url(id, production));

        var log = (await admin.Read<ActivityPageResponse>($"/api/orgs/{id}/activity")).Entries.Reverse().Skip(2);
        Assert.Equal(
        [
            (ActivityAction.ProductionCreated, null, "Hamlet"),
            (ActivityAction.TeamMemberAdded, "Ravi", "Hamlet"),
            (ActivityAction.TeamMemberChanged, "Ravi", "Hamlet"),
            (ActivityAction.TeamMemberRemoved, "Ravi", "Hamlet"),
            (ActivityAction.ProductionChanged, null, "Macbeth"),
            (ActivityAction.ProductionDeleted, null, "Macbeth"),
        ], log.Select(e => (e.Action, e.Subject, e.ProductionTitle)));
    }

    [Fact]
    public async Task Migration_keeps_existing_activity()
    {
        var connection = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "before_productions" }.ConnectionString;
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("AddActivity");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "AspNetUsers" ("Id", "DisplayName", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES ('00000000-0000-0000-0000-000000000001', 'Asha', false, false, false, false, 0);
            INSERT INTO "Organizations" ("Id", "Name", "TimeZone", "CreatedAt")
            VALUES ('00000000-0000-0000-0000-00000000000a', 'A', 'Asia/Kolkata', now());
            INSERT INTO "ActivityEntries" ("Id", "OrganizationId", "At", "ActorUserId", "Action", "Subject")
            VALUES (gen_random_uuid(), '00000000-0000-0000-0000-00000000000a', now(), '00000000-0000-0000-0000-000000000001', 'ContactAdded', 'Ravi');
            """);

        await migrator.MigrateAsync();

        var entry = Assert.Single(await db.ActivityEntries.IgnoreQueryFilters().ToListAsync());
        Assert.Equal((ActivityAction.ContactAdded, "Ravi", null), (entry.Action, entry.Subject, entry.ProductionTitle));
    }

    private async Task<(HttpClient Admin, Guid Id)> Group()
    {
        var admin = await factory.NewUser("Admin");
        return (admin, await admin.CreateOrganization());
    }

    private static string Url(Guid organization, Guid production) => $"/api/orgs/{organization}/productions/{production}";

    private static async Task<Guid> Create(
        HttpClient client, Guid organization, string title = "Hamlet", string? opensOn = null, string? closesOn = null)
    {
        var response = await client.PostAsJsonAsync($"/api/orgs/{organization}/productions",
            new { title, description = (string?)null, status = "Planning", opensOn, closesOn });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
    }

    private static Task<List<ProductionResponse>> List(HttpClient client, Guid organization) =>
        client.Read<List<ProductionResponse>>($"/api/orgs/{organization}/productions");

    private static Task<ProductionDetailResponse> Detail(HttpClient client, Guid organization, Guid production) =>
        client.Read<ProductionDetailResponse>(Url(organization, production));

    private static async Task<HttpStatusCode> Add(
        HttpClient client, Guid organization, Guid production, Guid contactId,
        Department department = Department.Cast, string? jobTitle = null) =>
        (await client.PostAsJsonAsync($"{Url(organization, production)}/team",
            new { contactId, department = department.ToString(), jobTitle })).StatusCode;

    /// <summary>Adds the first entry of a team and returns its ID.</summary>
    private static async Task<Guid> AddToTeam(HttpClient client, Guid organization, Guid production, Guid contactId)
    {
        Assert.Equal(HttpStatusCode.NoContent, await Add(client, organization, production, contactId));
        return Assert.Single((await Detail(client, organization, production)).Team).Id;
    }

    private static async Task<HttpStatusCode> Change(
        HttpClient client, Guid organization, Guid production, Guid entry, Department department) =>
        (await client.PutAsJsonAsync($"{Url(organization, production)}/team/{entry}",
            new { department = department.ToString(), jobTitle = (string?)null })).StatusCode;
}
