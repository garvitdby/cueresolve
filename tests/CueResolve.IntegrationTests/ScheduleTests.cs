using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using CueResolve.Api.Activity;
using CueResolve.Api.Productions;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.IntegrationTests;

public class ScheduleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Venue_is_created_changed_and_deleted()
    {
        var (admin, id, _) = await Group();
        var hall = await CreateVenue(admin, id, "  Main   Hall ", " 1 Mandi House ");
        Assert.Equal(new VenueResponse(hall, "Main Hall", "1 Mandi House", null), Assert.Single(await Venues(admin, id)));

        Assert.Equal(HttpStatusCode.Conflict, (await PostVenue(admin, id, "MAIN hall")).StatusCode);
        var studio = await CreateVenue(admin, id, "Studio");
        Assert.Equal(HttpStatusCode.Conflict, await PutVenue(admin, id, studio, "main hall"));
        Assert.Equal(HttpStatusCode.NoContent, await PutVenue(admin, id, hall, "MAIN HALL")); // Its own name.
        Assert.Equal("MAIN HALL", (await Venues(admin, id))[0].Name);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/orgs/{id}/venues/{hall}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/orgs/{id}/venues/{hall}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await PutVenue(admin, id, hall, "Gone"));
        Assert.Equal("Studio", Assert.Single(await Venues(admin, id)).Name);
    }

    [Fact]
    public async Task Venue_details_are_limited()
    {
        var (admin, id, _) = await Group();
        Assert.Equal(HttpStatusCode.BadRequest, (await PostVenue(admin, id, "  ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostVenue(admin, id, new('x', 101))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostVenue(admin, id, "x", new('x', 301))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostVenue(admin, id, "x", note: new('x', 2001))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostVenue(admin, id, new('x', 100), new('x', 300), new('x', 2000))).StatusCode);
    }

    [Fact]
    public async Task Event_is_created_changed_and_deleted()
    {
        var (admin, id, production) = await Group();
        var hall = await CreateVenue(admin, id, "Main Hall");
        var response = await Post(admin, id, Event(production, "2027-01-12T18:00", "2027-01-12T21:00", hall, title: "  Act  1 ", note: " Bring scripts "));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<EventResponse>(OrganizationHelpers.Json))!;
        Assert.Equivalent(new EventResponse(created.Id, production, "Hamlet", EventType.Rehearsal, "Act 1",
            new(2027, 1, 12, 18, 0, 0), new(2027, 1, 12, 21, 0, 0), hall, "Main Hall", "Bring scripts", false, [], [], created.AcceptsReplies, [], null, false), created, strict: true);
        Assert.Equivalent(created, Assert.Single(await Events(admin, id)), strict: true);
        // The page shows these as they are, so they must not carry an offset.
        Assert.Contains("\"startsAt\":\"2027-01-12T18:00:00\"", await admin.GetStringAsync($"/api/orgs/{id}/events?from=2027-01-01&to=2027-02-01"));

        Assert.Equal(HttpStatusCode.NoContent, await Put(admin, id, created.Id,
            Event(production, "2027-01-13T10:00", "2027-01-13T11:00", type: "WorkCall")));
        var changed = Assert.Single(await Events(admin, id));
        Assert.Equal((EventType.WorkCall, null, null, new DateTime(2027, 1, 13, 10, 0, 0)),
            (changed.Type, changed.Title, changed.VenueName, changed.StartsAt));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/orgs/{id}/events/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/orgs/{id}/events/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await Put(admin, id, created.Id, Event(production)));
        Assert.Empty(await Events(admin, id));
    }

    [Theory]
    [InlineData("2027-01-12T18:00", "2027-01-12T18:00")]
    [InlineData("2027-01-12T18:00", "2027-01-12T17:00")]
    [InlineData("2027-01-12T18:00", "2027-01-13T18:00")]
    [InlineData("2027-01-12T18:00:00Z", "2027-01-12T21:00:00Z")]
    [InlineData("1999-12-31T18:00", "1999-12-31T21:00")]
    [InlineData("9999-12-31T18:00", "9999-12-31T21:00")]
    [InlineData("0001-01-01T00:00", "0001-01-01T01:00")]
    public async Task Impossible_times_are_refused(string startsAt, string endsAt)
    {
        var (admin, id, production) = await Group();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, id, Event(production, startsAt, endsAt))).StatusCode);
    }

    [Fact]
    public async Task Invalid_details_are_refused()
    {
        var (admin, id, production) = await Group();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, id, Event(production, type: "Party"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, id, Event(production, title: new('x', 201)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, id, Event(production, note: new('x', 2001)))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(admin, id, Event(production, title: new('x', 200), note: new('x', 2000)))).StatusCode);
    }

    [Fact]
    public async Task Simultaneous_bookings_of_a_venue_give_one_success()
    {
        var (admin, id, production) = await Group();
        var hall = await CreateVenue(admin, id, "Main Hall");
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async i =>
            (await Post(admin, id, Event(production, $"2027-01-12T18:0{i}", "2027-01-12T21:00", hall))).StatusCode));
        Assert.Single(results, HttpStatusCode.Created);
        Assert.Equal(4, results.Count(r => r == HttpStatusCode.Conflict));
        Assert.Single(await Events(admin, id));
    }

    [Fact]
    public async Task The_database_itself_refuses_a_double_booking()
    {
        var (admin, id, production) = await Group();
        var hall = await CreateVenue(admin, id, "Main Hall");
        await Create(admin, id, Event(production, "2027-01-12T18:00", "2027-01-12T21:00", hall));

        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        async Task Insert(string start, string end, bool cancelled = false)
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO "ScheduledEvents" ("Id", "OrganizationId", "ProductionId", "Type", "VenueId", "StartsAt", "EndsAt", "IsCancelled")
                VALUES (gen_random_uuid(), $1, $2, 'Rehearsal', $3, $4::timestamptz, $5::timestamptz, $6)
                """, connection)
            {
                Parameters = { new() { Value = id }, new() { Value = production }, new() { Value = hall },
                    new() { Value = start }, new() { Value = end }, new() { Value = cancelled } },
            };
            await command.ExecuteNonQueryAsync();
        }

        var error = await Assert.ThrowsAsync<PostgresException>(() => Insert("2027-01-12 20:59+05:30", "2027-01-12 22:00+05:30"));
        Assert.Equal(("23P01", "EX_ScheduledEvents_Venue"), (error.SqlState, error.ConstraintName));
        error = await Assert.ThrowsAsync<PostgresException>(() => Insert("2027-01-13 10:00+05:30", "2027-01-13 10:00+05:30"));
        Assert.Equal("CK_ScheduledEvents_Order", error.ConstraintName);
        await Insert("2027-01-12 21:00+05:30", "2027-01-12 22:00+05:30");
        await Insert("2027-01-12 18:00+05:30", "2027-01-12 21:00+05:30", cancelled: true);
    }

    [Fact]
    public async Task Only_real_overlaps_clash()
    {
        var (admin, id, production) = await Group();
        var hall = await CreateVenue(admin, id, "Main Hall");
        var studio = await CreateVenue(admin, id, "Studio");
        var first = await Create(admin, id, Event(production, "2027-01-12T18:00", "2027-01-12T21:00", hall));

        var clash = await Post(admin, id, Event(production, "2027-01-12T20:00", "2027-01-12T22:00", hall));
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Contains("Main Hall is already booked 6:00 pm to 9:00 pm on 12 Jan for Hamlet.", await clash.Content.ReadAsStringAsync());

        await Create(admin, id, Event(production, "2027-01-12T21:00", "2027-01-12T22:00", hall)); // Back to back.
        await Create(admin, id, Event(production, "2027-01-12T18:00", "2027-01-12T21:00", studio));
        await Create(admin, id, Event(production, "2027-01-12T18:00", "2027-01-12T21:00")); // No venue yet.
        await Create(admin, id, Event(production, "2027-01-12T18:00", "2027-01-12T21:00"));

        // Its own old time is not a clash, but the next event is.
        Assert.Equal(HttpStatusCode.NoContent, await Put(admin, id, first, Event(production, "2027-01-12T17:00", "2027-01-12T20:00", hall)));
        Assert.Equal(HttpStatusCode.Conflict, await Put(admin, id, first, Event(production, "2027-01-12T17:00", "2027-01-12T21:30", hall)));

        await Create(admin, id, Event(production, "2027-01-14T22:00", "2027-01-15T02:00", hall)); // Overnight.
        Assert.Equal(HttpStatusCode.Conflict, (await Post(admin, id, Event(production, "2027-01-15T01:00", "2027-01-15T03:00", hall))).StatusCode);
    }

    [Fact]
    public async Task Cancelling_frees_the_venue_and_restoring_checks_it_again()
    {
        var (admin, id, production) = await Group();
        var hall = await CreateVenue(admin, id, "Main Hall");
        var first = await Create(admin, id, Event(production, venueId: hall));
        Assert.Equal(HttpStatusCode.NoContent, await Cancel(admin, id, first));
        Assert.True(Assert.Single(await Events(admin, id)).IsCancelled);

        var second = await Create(admin, id, Event(production, venueId: hall));
        Assert.Equal(HttpStatusCode.Conflict, await Cancel(admin, id, first, false));
        await admin.DeleteAsync($"/api/orgs/{id}/events/{second}");
        Assert.Equal(HttpStatusCode.NoContent, await Cancel(admin, id, first, false));
        Assert.False(Assert.Single(await Events(admin, id)).IsCancelled);
    }

    [Fact]
    public async Task Cancelling_and_editing_leave_each_other_alone()
    {
        var (admin, id, production) = await Group();
        var scheduled = await Create(admin, id, Event(production));
        await Put(admin, id, scheduled, Event(production, "2027-01-12T16:00", "2027-01-12T17:00"));
        await Cancel(admin, id, scheduled);
        await Put(admin, id, scheduled, Event(production, "2027-01-12T16:00", "2027-01-12T17:00", title: "Act 1"));
        var result = Assert.Single(await Events(admin, id));
        Assert.Equal((true, "Act 1", new DateTime(2027, 1, 12, 16, 0, 0)), (result.IsCancelled, result.Title, result.StartsAt));
    }

    [Fact]
    public async Task A_range_follows_the_days_of_the_organization()
    {
        var (admin, id, production) = await Group();
        await Create(admin, id, Event(production, "2027-01-11T22:00", "2027-01-12T00:00", title: "before"));
        await Create(admin, id, Event(production, "2027-01-11T23:00", "2027-01-12T00:30", title: "into"));
        await Create(admin, id, Event(production, "2027-01-12T00:00", "2027-01-12T01:00", title: "first"));
        await Create(admin, id, Event(production, "2027-01-12T23:59", "2027-01-13T01:00", title: "last"));
        await Create(admin, id, Event(production, "2027-01-13T00:00", "2027-01-13T01:00", title: "after"));
        Assert.Equal(["into", "first", "last"], (await Events(admin, id, "2027-01-12", "2027-01-13")).Select(e => e.Title));
    }

    [Theory]
    [InlineData("?from=2027-01-01&to=2027-01-01")]
    [InlineData("?from=2027-01-02&to=2027-01-01")]
    [InlineData("?from=2027-01-01&to=2027-04-12")]
    [InlineData("?from=0001-01-01&to=0001-01-02")]
    [InlineData("?from=9999-12-30&to=9999-12-31")]
    [InlineData("?from=2027-01-01")]
    [InlineData("")]
    public async Task Impossible_ranges_are_refused(string query)
    {
        var (admin, id, _) = await Group();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/orgs/{id}/events{query}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/orgs/{id}/events?from=2027-01-01&to=2027-04-11")).StatusCode);
    }

    [Theory]
    [InlineData(OrganizationRole.Admin, true)]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Everyone_reads_the_schedule_but_few_change_it(OrganizationRole role, bool manages)
    {
        var (admin, id, production) = await Group();
        var client = await factory.Join(admin, id, role);
        var hall = await CreateVenue(admin, id, "Main Hall");
        var spare = await CreateVenue(admin, id, "Spare");
        var existing = await Create(admin, id, Event(production, venueId: hall));

        Assert.Single(await Events(client, id));
        Assert.Equal(2, (await Venues(client, id)).Count);
        HttpStatusCode Expect(HttpStatusCode success) => manages ? success : HttpStatusCode.Forbidden;
        Assert.Equal(Expect(HttpStatusCode.Created), (await Post(client, id, Event(production))).StatusCode);
        Assert.Equal(Expect(HttpStatusCode.NoContent), await Put(client, id, existing, Event(production)));
        Assert.Equal(Expect(HttpStatusCode.NoContent), await Cancel(client, id, existing));
        Assert.Equal(Expect(HttpStatusCode.NoContent), (await client.DeleteAsync($"/api/orgs/{id}/events/{existing}")).StatusCode);
        Assert.Equal(Expect(HttpStatusCode.Created), (await PostVenue(client, id, "New")).StatusCode);
        Assert.Equal(Expect(HttpStatusCode.NoContent), await PutVenue(client, id, spare, "Changed"));
        Assert.Equal(Expect(HttpStatusCode.NoContent), (await client.DeleteAsync($"/api/orgs/{id}/venues/{spare}")).StatusCode);
    }

    [Fact]
    public async Task Ids_from_another_organization_are_not_found()
    {
        var (victim, theirs, theirProduction) = await Group();
        var theirVenue = await CreateVenue(victim, theirs, "Main Hall");
        var theirEvent = await Create(victim, theirs, Event(theirProduction, venueId: theirVenue));
        var (attacker, own, production) = await Group();
        var ownEvent = await Create(attacker, own, Event(production));

        Assert.Empty(await Venues(attacker, own));
        Assert.Single(await Events(attacker, own));
        Assert.Equal(HttpStatusCode.NotFound, await PutVenue(attacker, own, theirVenue, "Mine"));
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.DeleteAsync($"/api/orgs/{own}/venues/{theirVenue}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await Put(attacker, own, theirEvent, Event(production)));
        Assert.Equal(HttpStatusCode.NotFound, await Cancel(attacker, own, theirEvent));
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.DeleteAsync($"/api/orgs/{own}/events/{theirEvent}")).StatusCode);
        foreach (var body in new[] { Event(theirProduction), Event(production, venueId: theirVenue) })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Post(attacker, own, body)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, await Put(attacker, own, ownEvent, body));
        }
        Assert.Equal("Main Hall", Assert.Single(await Events(victim, theirs)).VenueName);
    }

    [Fact]
    public async Task A_used_venue_stays_and_a_deleted_production_takes_its_events()
    {
        var (admin, id, production) = await Group();
        var hall = await CreateVenue(admin, id, "Main Hall");
        await Cancel(admin, id, await Create(admin, id, Event(production, venueId: hall)));
        var refused = await admin.DeleteAsync($"/api/orgs/{id}/venues/{hall}");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("used by 1 event,", await refused.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/orgs/{id}/productions/{production}")).StatusCode);
        Assert.Empty(await Events(admin, id));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/orgs/{id}/venues/{hall}")).StatusCode);
    }

    [Fact]
    public async Task Totals_are_limited()
    {
        var (admin, id, production) = await Group();
        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("""
                INSERT INTO "Venues" ("Id", "OrganizationId", "Name") SELECT gen_random_uuid(), $1, 'V' || n FROM generate_series(1, $3) n;
                """.Replace("$3", $"{VenueEndpoints.MaxVenues - 1}"), connection) { Parameters = { new() { Value = id } } };
            await command.ExecuteNonQueryAsync();
            await using var events = new NpgsqlCommand($"""
                INSERT INTO "ScheduledEvents" ("Id", "OrganizationId", "ProductionId", "Type", "StartsAt", "EndsAt", "IsCancelled")
                SELECT gen_random_uuid(), $1, $2, 'Rehearsal', '2030-01-01', '2030-01-02', false FROM generate_series(1, {EventEndpoints.MaxEvents - 1})
                """, connection) { Parameters = { new() { Value = id }, new() { Value = production } } };
            await events.ExecuteNonQueryAsync();
        }
        Assert.Equal(HttpStatusCode.Created, (await PostVenue(admin, id, "Last")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostVenue(admin, id, "One more")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(admin, id, Event(production))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(admin, id, Event(production))).StatusCode);
    }

    [Fact]
    public async Task Changes_leave_one_activity_entry_each()
    {
        var (admin, id, production) = await Group();
        var hall = await CreateVenue(admin, id, "Main Hall", "secret address", "secret note");
        await PutVenue(admin, id, hall, "Main Hall", "secret address", "secret note"); // Nothing changes.
        await PutVenue(admin, id, hall, "Hall");
        // Just after midnight in India, which is still the day before in UTC.
        object Body(string type = "Rehearsal") =>
            Event(production, "2027-01-12T00:30", "2027-01-12T02:00", hall, type, note: "secret note");
        var scheduled = await Create(admin, id, Body());
        await Post(admin, id, Body()); // Refused: double booking.
        await Put(admin, id, scheduled, Body()); // Nothing changes.
        await Put(admin, id, scheduled, Body("Performance"));
        await Cancel(admin, id, scheduled);
        await Cancel(admin, id, scheduled); // Nothing changes.
        await Cancel(admin, id, scheduled, false);
        await admin.DeleteAsync($"/api/orgs/{id}/events/{scheduled}");
        await admin.DeleteAsync($"/api/orgs/{id}/venues/{hall}");

        var raw = await admin.GetStringAsync($"/api/orgs/{id}/activity");
        Assert.DoesNotContain("secret", raw);
        var log = (await admin.Read<ActivityPageResponse>($"/api/orgs/{id}/activity")).Entries.Reverse().Skip(2);
        var day = new DateOnly(2027, 1, 12);
        Assert.Equal(
        [
            (ActivityAction.VenueAdded, "Main Hall", null, null, null),
            (ActivityAction.VenueChanged, "Hall", null, null, null),
            (ActivityAction.EventScheduled, null, "Hamlet", EventType.Rehearsal, day),
            (ActivityAction.EventChanged, null, "Hamlet", EventType.Performance, day),
            (ActivityAction.EventCancelled, null, "Hamlet", EventType.Performance, day),
            (ActivityAction.EventRestored, null, "Hamlet", EventType.Performance, day),
            (ActivityAction.EventDeleted, null, "Hamlet", EventType.Performance, day),
            (ActivityAction.VenueDeleted, "Hall", null, null, null),
        ], log.Select(e => (e.Action, e.Subject, e.ProductionTitle, e.EventType, e.EventDate)));
    }

    [Fact]
    public async Task Migration_keeps_existing_productions_and_activity()
    {
        var connection = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "before_schedule" }.ConnectionString;
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("AddProductions");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "AspNetUsers" ("Id", "DisplayName", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES ('00000000-0000-0000-0000-000000000001', 'Asha', false, false, false, false, 0);
            INSERT INTO "Organizations" ("Id", "Name", "TimeZone", "CreatedAt")
            VALUES ('00000000-0000-0000-0000-00000000000a', 'A', 'Asia/Kolkata', now());
            INSERT INTO "Productions" ("Id", "OrganizationId", "Title", "Status", "CreatedAt")
            VALUES (gen_random_uuid(), '00000000-0000-0000-0000-00000000000a', 'Hamlet', 'Planning', now());
            INSERT INTO "ActivityEntries" ("Id", "OrganizationId", "At", "ActorUserId", "Action", "ProductionTitle")
            VALUES (gen_random_uuid(), '00000000-0000-0000-0000-00000000000a', now(), '00000000-0000-0000-0000-000000000001', 'ProductionCreated', 'Hamlet');
            """);

        await migrator.MigrateAsync();

        Assert.Equal("Hamlet", Assert.Single(await db.Productions.IgnoreQueryFilters().ToListAsync()).Title);
        var entry = Assert.Single(await db.ActivityEntries.IgnoreQueryFilters().ToListAsync());
        Assert.Equal((ActivityAction.ProductionCreated, "Hamlet", null, null), (entry.Action, entry.ProductionTitle, entry.EventType, entry.EventDate));
    }

    private async Task<(HttpClient Admin, Guid Id, Guid Production)> Group()
    {
        var admin = await factory.NewUser("Admin");
        var id = await admin.CreateOrganization();
        var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
            new { title = "Hamlet", description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (admin, id, (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id);
    }

    private static object Event(
        Guid productionId, string startsAt = "2027-01-12T18:00", string endsAt = "2027-01-12T21:00", Guid? venueId = null,
        string type = "Rehearsal", string? title = null, string? note = null) =>
        new { productionId, type, title, startsAt = Seconds(startsAt), endsAt = Seconds(endsAt), venueId, note };

    private static string Seconds(string time) => time.Length == 16 ? time + ":00" : time;

    private static Task<HttpResponseMessage> Post(HttpClient client, Guid organization, object body) =>
        client.PostAsJsonAsync($"/api/orgs/{organization}/events", body);

    private static async Task<Guid> Create(HttpClient client, Guid organization, object body)
    {
        var response = await Post(client, organization, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EventResponse>(OrganizationHelpers.Json))!.Id;
    }

    private static async Task<HttpStatusCode> Put(HttpClient client, Guid organization, Guid scheduled, object body) =>
        (await client.PutAsJsonAsync($"/api/orgs/{organization}/events/{scheduled}", body)).StatusCode;

    private static async Task<HttpStatusCode> Cancel(HttpClient client, Guid organization, Guid scheduled, bool isCancelled = true) =>
        (await client.PutAsJsonAsync($"/api/orgs/{organization}/events/{scheduled}/cancellation", new { isCancelled })).StatusCode;

    private static Task<List<EventResponse>> Events(
        HttpClient client, Guid organization, string from = "2027-01-01", string to = "2027-02-01") =>
        client.Read<List<EventResponse>>($"/api/orgs/{organization}/events?from={from}&to={to}");

    private static Task<HttpResponseMessage> PostVenue(
        HttpClient client, Guid organization, string name, string? address = null, string? note = null) =>
        client.PostAsJsonAsync($"/api/orgs/{organization}/venues", new { name, address, note });

    private static async Task<Guid> CreateVenue(
        HttpClient client, Guid organization, string name, string? address = null, string? note = null)
    {
        var response = await PostVenue(client, organization, name, address, note);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<VenueResponse>(OrganizationHelpers.Json))!.Id;
    }

    private static async Task<HttpStatusCode> PutVenue(
        HttpClient client, Guid organization, Guid venue, string name, string? address = null, string? note = null) =>
        (await client.PutAsJsonAsync($"/api/orgs/{organization}/venues/{venue}", new { name, address, note })).StatusCode;

    private static Task<List<VenueResponse>> Venues(HttpClient client, Guid organization) =>
        client.Read<List<VenueResponse>>($"/api/orgs/{organization}/venues");
}
