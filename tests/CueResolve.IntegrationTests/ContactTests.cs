using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using CueResolve.Api.Contacts;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.IntegrationTests;

/// <summary>Contacts, and how joining links a person to theirs.</summary>
public class ContactTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task Details_are_cleaned_and_can_be_changed()
    {
        var (admin, id) = await Group();
        var contact = await admin.CreateContact(id, "  Ravi  Kumar ", "98765 43210", "Ravi@Example.com", ["Actor", "actor"], " Tall ");
        var saved = (await admin.Contacts(id)).Single(c => c.Id == contact);
        Assert.Equal(("Ravi Kumar", "+919876543210", "ravi@example.com", "Tall", false),
            (saved.Name, saved.Phone, saved.Email, saved.Note, saved.IsMember));
        Assert.Equal(["actor"], saved.Tags);

        var response = await admin.PutAsJsonAsync($"/api/orgs/{id}/contacts/{contact}",
            new { name = "Ravi K", phone = "", email = (string?)null, tags = new[] { "lights" }, note = "" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        saved = (await admin.Contacts(id)).Single(c => c.Id == contact);
        Assert.Equal(("Ravi K", null, null, null), (saved.Name, saved.Phone, saved.Email, saved.Note));
        Assert.Equal(["lights"], saved.Tags);
    }

    [Theory]
    [InlineData(" ", null, null)]
    [InlineData("Ravi", "9.19E+11", null)]
    [InlineData("Ravi", null, "not an email")]
    public async Task Bad_details_are_refused(string name, string? phone, string? email)
    {
        var (admin, id) = await Group();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostContact(id, name, phone, email)).StatusCode);
    }

    [Fact]
    public async Task Own_view_leaves_out_the_private_note()
    {
        var (admin, id) = await Group();
        var contact = await admin.CreateContact(id, "Ravi", "98765 43210", note: "SECRET");
        var member = await JoinPersonally(admin, id, contact);

        var body = await member.GetStringAsync($"/api/orgs/{id}/contacts/me");
        Assert.Contains("+919876543210", body.Replace("\\u002B", "+"));
        Assert.DoesNotContain("SECRET", body);
        Assert.DoesNotContain("note", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Ids_from_another_organization_are_not_found()
    {
        var (victim, theirs) = await Group();
        var target = await victim.CreateContact(theirs, "Target", note: "x");
        var (attacker, own) = await Group();
        var mine = await attacker.CreateContact(own, "Mine");
        var details = new { name = "Hacked", phone = "", email = "", tags = Array.Empty<string>(), note = "" };

        Assert.Equal(HttpStatusCode.NotFound, (await attacker.PutAsJsonAsync($"/api/orgs/{own}/contacts/{target}", details)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.DeleteAsync($"/api/orgs/{own}/contacts/{target}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await attacker.Merge(own, mine, target));
        Assert.Equal(HttpStatusCode.NotFound, await attacker.Merge(own, target, mine));
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.PostAsJsonAsync($"/api/orgs/{own}/invites",
            new { role = "Cast", expiresInDays = 7, maxUses = 1, contactId = target })).StatusCode);
        Assert.Contains(await victim.Contacts(theirs), c => c.Id == target && c.Name == "Target" && c.Note == "x");
    }

    [Fact]
    public async Task Creator_and_unknown_joiner_get_new_contacts()
    {
        var (admin, id) = await Group("Asha");
        await factory.Join(admin, id, OrganizationRole.Cast, "Ravi");
        Assert.Equal([("Asha", true), ("Ravi", true)], (await admin.Contacts(id)).Select(c => (c.Name, c.IsMember)));
    }

    [Theory]
    [InlineData(1, true, true)]
    [InlineData(1, false, false)] // Google has not verified the address
    [InlineData(2, true, false)] // cannot tell which one it is
    public async Task Shared_link_matches_one_verified_email(int contactsWithEmail, bool emailVerified, bool linked)
    {
        var (admin, id) = await Group();
        var email = NewEmail();
        var contacts = new List<Guid>();
        for (var i = 0; i < contactsWithEmail; i++) contacts.Add(await admin.CreateContact(id, "From the list", email: email.ToUpperInvariant()));

        var member = await factory.NewUser("From Google", email, emailVerified);
        Assert.Equal(HttpStatusCode.OK, await member.Accept((await admin.CreateInvite(id, OrganizationRole.Cast)).Token));

        var all = await admin.Contacts(id);
        Assert.Equal(linked, all.Single(c => c.Id == contacts[0]).IsMember);
        Assert.Equal(1 + contactsWithEmail + (linked ? 0 : 1), all.Count);
        Assert.Equal(linked ? "From the list" : "From Google", (await member.Read<OwnContactResponse>($"/api/orgs/{id}/contacts/me")).Name);
    }

    [Fact]
    public async Task Already_linked_contact_is_not_taken_over_by_the_same_email()
    {
        var (admin, id) = await Group();
        var email = NewEmail();
        var contact = await admin.CreateContact(id, "Ravi", email: email);
        await JoinPersonally(admin, id, contact);

        var other = await factory.NewUser("Other", email);
        await other.Accept((await admin.CreateInvite(id, OrganizationRole.Cast)).Token);
        Assert.Equal("Other", (await other.Read<OwnContactResponse>($"/api/orgs/{id}/contacts/me")).Name);
    }

    [Fact]
    public async Task Personal_link_works_once_and_links_that_contact()
    {
        var (admin, id) = await Group();
        var contact = await admin.CreateContact(id, "Ravi", email: "old@example.com");
        var first = (await admin.CreateInvite(id, OrganizationRole.Crew, 50, contact)).Token;
        var second = (await admin.CreateInvite(id, OrganizationRole.Crew, 50, contact)).Token;

        Assert.Equal(HttpStatusCode.OK, await (await factory.NewUser("Google name")).Accept(first));

        var saved = (await admin.Contacts(id)).Single(c => c.Id == contact);
        Assert.Equal(("Ravi", "old@example.com", true), (saved.Name, saved.Email, saved.IsMember));
        Assert.Equal(2, (await admin.Contacts(id)).Count);
        var late = await factory.NewUser();
        Assert.Equal(HttpStatusCode.NotFound, await late.Accept(first));
        Assert.Equal(HttpStatusCode.NotFound, await late.Accept(second));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/orgs/{id}/invites",
            new { role = "Cast", expiresInDays = 7, maxUses = 1, contactId = contact })).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_contact_ends_its_personal_link()
    {
        var (admin, id) = await Group();
        var contact = await admin.CreateContact(id, "Ravi");
        var token = (await admin.CreateInvite(id, OrganizationRole.Cast, contactId: contact)).Token;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/orgs/{id}/contacts/{contact}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await (await factory.NewUser()).Accept(token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Contact_outlives_the_membership_and_is_found_again(bool removed)
    {
        var (admin, id) = await Group();
        var contact = await admin.CreateContact(id, "Ravi");
        var member = await JoinPersonally(admin, id, contact);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/orgs/{id}/contacts/{contact}")).StatusCode);

        var url = $"/api/orgs/{id}/members/";
        var response = removed ? await admin.DeleteAsync(url + await member.OwnMemberId(id)) : await member.DeleteAsync(url + "me");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False((await admin.Contacts(id)).Single(c => c.Id == contact).IsMember);

        // The blank email was filled in on joining, so a shared link now finds the same contact.
        await member.Accept((await admin.CreateInvite(id, OrganizationRole.Cast)).Token);
        Assert.True((await admin.Contacts(id)).Single(c => c.Id == contact).IsMember);
        Assert.Equal(2, (await admin.Contacts(id)).Count);
    }

    [Fact]
    public async Task Merging_moves_the_login_to_the_kept_contact()
    {
        var (admin, id) = await Group("Asha");
        var kept = await admin.CreateContact(id, "Ravi Kumar", "98765 43210");
        var token = (await admin.CreateInvite(id, OrganizationRole.Cast, contactId: kept)).Token;
        var member = await factory.Join(admin, id, OrganizationRole.Cast, "ravi.k");
        var duplicate = (await admin.Contacts(id)).Single(c => c.Name == "ravi.k").Id;

        Assert.Equal(HttpStatusCode.Conflict, await admin.Merge(id, kept, kept));
        Assert.Equal(HttpStatusCode.NoContent, await admin.Merge(id, kept, duplicate));

        Assert.Equal(2, (await admin.Contacts(id)).Count);
        var own = await member.Read<OwnContactResponse>($"/api/orgs/{id}/contacts/me");
        Assert.Equal(("Ravi Kumar", "+919876543210"), (own.Name, own.Phone));
        Assert.NotNull(own.Email);
        Assert.Equal(HttpStatusCode.NotFound, await (await factory.NewUser()).Accept(token));

        var asha = (await admin.Contacts(id)).Single(c => c.Name == "Asha").Id;
        Assert.Equal(HttpStatusCode.Conflict, await admin.Merge(id, kept, asha));
    }

    [Fact]
    public async Task Migration_gives_each_existing_member_one_contact()
    {
        var connection = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "before_contacts" }.ConnectionString;
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("AddOrganizations");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "AspNetUsers" ("Id", "DisplayName", "Email", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES ('00000000-0000-0000-0000-000000000001', 'Asha', 'Asha@Example.com', false, false, false, false, 0),
                   ('00000000-0000-0000-0000-000000000002', '', NULL, false, false, false, false, 0);
            INSERT INTO "Organizations" ("Id", "Name", "TimeZone", "CreatedAt")
            VALUES ('00000000-0000-0000-0000-00000000000a', 'A', 'Asia/Kolkata', now()), ('00000000-0000-0000-0000-00000000000b', 'B', 'Asia/Kolkata', now());
            INSERT INTO "OrganizationMembers" ("Id", "OrganizationId", "UserId", "Role", "JoinedAt")
            VALUES (gen_random_uuid(), '00000000-0000-0000-0000-00000000000a', '00000000-0000-0000-0000-000000000001', 'Admin', now()),
                   (gen_random_uuid(), '00000000-0000-0000-0000-00000000000b', '00000000-0000-0000-0000-000000000001', 'Cast', now()),
                   (gen_random_uuid(), '00000000-0000-0000-0000-00000000000b', '00000000-0000-0000-0000-000000000002', 'Cast', now());
            """);

        await migrator.MigrateAsync();

        var contacts = await db.Contacts.IgnoreQueryFilters().OrderBy(c => c.OrganizationId).ThenBy(c => c.Name).ToListAsync();
        Assert.Equal([("Asha", "asha@example.com"), ("Asha", "asha@example.com"), ("Member", null)], contacts.Select(c => (c.Name, c.Email)));
        Assert.All(contacts, c => Assert.NotNull(c.UserId));
    }

    private async Task<(HttpClient Admin, Guid Id)> Group(string name = "Admin")
    {
        var admin = await factory.NewUser(name);
        return (admin, await admin.CreateOrganization());
    }

    private async Task<HttpClient> JoinPersonally(HttpClient admin, Guid id, Guid contact)
    {
        var member = await factory.NewUser("Google name");
        Assert.Equal(HttpStatusCode.OK, await member.Accept((await admin.CreateInvite(id, OrganizationRole.Cast, contactId: contact)).Token));
        return member;
    }
}
