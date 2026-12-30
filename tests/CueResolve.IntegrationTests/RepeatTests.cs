using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using CueResolve.Api.Activity;
using CueResolve.Api.Productions;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scheduling;

namespace CueResolve.IntegrationTests;

/// <summary>Scheduling the same event on many dates: the check before, and saving all or none.</summary>
public class RepeatTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] Weeks = ["2027-01-12", "2027-01-19", "2027-01-26"];

    [Fact]
    public async Task Every_date_becomes_its_own_event_with_one_activity_entry()
    {
        var g = await NewGroup();
        var (hall, ravi) = (await g.AddVenue(), await g.AddPerson("Ravi"));
        Assert.Equal(HttpStatusCode.NoContent, (await g.Save(Weeks, hall, [ravi, ravi], title: "Act 1")).StatusCode);

        var events = await g.Events();
        Assert.Equal(Weeks.Select(w => DateTime.Parse($"{w}T18:00")), events.Select(e => e.StartsAt));
        Assert.All(events, e => Assert.Equal(("Act 1", "Main Hall", "Ravi", null, 0),
            (e.Title, e.VenueName, Assert.Single(e.Called).Name, e.OverrideReason, e.Conflicts!.Count)));

        await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/events/{events[0].Id}");
        Assert.Equal(2, (await g.Events()).Count);

        var entries = (await g.Admin.Read<ActivityPageResponse>($"/api/orgs/{g.Id}/activity")).Entries;
        var entry = Assert.Single(entries, e => e.Action is ActivityAction.EventsScheduled or ActivityAction.EventScheduled);
        Assert.Equal((ActivityAction.EventsScheduled, "Hamlet", EventType.Rehearsal, new DateOnly(2027, 1, 12), 3),
            (entry.Action, entry.ProductionTitle, entry.EventType, entry.EventDate, entry.Count));
    }

    [Fact]
    public async Task One_date_reads_as_a_single_event_in_the_activity()
    {
        var g = await NewGroup();
        Assert.Equal(HttpStatusCode.NoContent, (await g.Save(["2027-01-12"])).StatusCode);
        var entry = (await g.Admin.Read<ActivityPageResponse>($"/api/orgs/{g.Id}/activity")).Entries[0];
        Assert.Equal((ActivityAction.EventScheduled, null), (entry.Action, entry.Count));
    }

    [Fact]
    public async Task The_check_names_what_is_in_the_way_and_saves_nothing()
    {
        var g = await NewGroup();
        var (hall, ravi) = (await g.AddVenue(), await g.AddPerson("Ravi"));
        await g.Save(["2027-01-12"], hall);
        await g.Away(ravi, "2027-01-19");

        var dates = await g.Check(Weeks, hall, [ravi]);
        Assert.Equal("Main Hall is already booked 6:00 pm to 9:00 pm on 12 Jan for Hamlet.", dates[0].Problem);
        Assert.Equal((null, "Ravi"), (dates[1].Problem, Assert.Single(dates[1].Conflicts).Name));
        Assert.Equal((null, 0, null), (dates[2].Problem, dates[2].Conflicts.Count, dates[2].ConflictsSeen));
        Assert.Single(await g.Events());
    }

    [Fact]
    public async Task A_date_that_cannot_exist_is_only_a_problem_for_itself()
    {
        var g = await NewGroup();
        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("""UPDATE "Organizations" SET "TimeZone" = 'Europe/London' WHERE "Id" = $1""", connection)
            { Parameters = { new() { Value = g.Id } } };
            await command.ExecuteNonQueryAsync();
        }
        string[] days = ["2027-03-21", "2027-03-28"]; // The clocks skip 1:30 on the second.
        var dates = await g.Check(days, start: "01:30", end: "04:00");
        Assert.Null(dates[0].Problem);
        Assert.Contains("not a time that exists", dates[1].Problem);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Save(days, start: "01:30", end: "04:00")).StatusCode);
    }

    [Fact]
    public async Task One_reason_is_kept_only_where_someone_is_away()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        await g.Away(ravi, "2027-01-19");
        var seen = (await g.Check(Weeks, contacts: [ravi])).Select(d => d.ConflictsSeen).ToArray();

        Assert.Equal(HttpStatusCode.Conflict, (await g.Save(Weeks, contacts: [ravi], seen: seen)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Save(Weeks, contacts: [ravi], seen: seen, reason: "  ")).StatusCode);
        Assert.Empty(await g.Events());
        Assert.Equal(HttpStatusCode.NoContent, (await g.Save(Weeks, contacts: [ravi], seen: seen, reason: "Agreed")).StatusCode);
        var events = await g.Events();
        Assert.Equal([null, "Agreed", null], events.Select(e => e.OverrideReason));
        Assert.True(Assert.Single(events[1].Conflicts!).IsOverridden);
    }

    [Fact]
    public async Task A_change_since_the_check_saves_nothing()
    {
        var g = await NewGroup();
        var (hall, ravi) = (await g.AddVenue(), await g.AddPerson("Ravi"));
        await g.Away(ravi, "2027-01-19");
        var seen = (await g.Check(Weeks, hall, [ravi])).Select(d => d.ConflictsSeen).ToArray();

        // A reason given for one conflict must not cover another that nobody has seen.
        await g.Away(ravi, "2027-01-26");
        var refused = await g.Save(Weeks, hall, [ravi], seen: seen, reason: "Agreed");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("Who is free has changed since you checked. Nothing was saved.",
            (await refused.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);

        seen = (await g.Check(Weeks, hall, [ravi])).Select(d => d.ConflictsSeen).ToArray();
        await g.Save(["2027-01-26"], hall);
        refused = await g.Save(Weeks, hall, [ravi], seen: seen, reason: "Agreed");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("on 26 Jan for Hamlet. Nothing was saved.", (await refused.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
        Assert.Single(await g.Events());
    }

    [Fact]
    public async Task Simultaneous_repeats_in_one_venue_give_one_success()
    {
        var g = await NewGroup();
        var hall = await g.AddVenue();
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ => (await g.Save(Weeks, hall)).StatusCode));
        Assert.Single(results, HttpStatusCode.NoContent);
        Assert.Equal(4, results.Count(r => r == HttpStatusCode.Conflict));
        Assert.Equal(3, (await g.Events()).Count);
    }

    [Fact]
    public async Task Trying_again_after_a_lost_answer_saves_nothing_more()
    {
        var g = await NewGroup();
        var attempt = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await g.Send(g.Admin, "batch", Weeks, id: attempt)).StatusCode);
        foreach (var days in new[] { Weeks, Weeks[1..] })
        {
            var again = await g.Send(g.Admin, "batch", days, id: attempt);
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
            Assert.Contains("already saved", (await again.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Send(g.Admin, "batch", Weeks, id: Guid.Empty)).StatusCode);
        Assert.Equal(3, (await g.Events()).Count);
    }

    [Fact]
    public async Task Dates_are_limited()
    {
        var g = await NewGroup();
        string[] Days(int count, int step = 1) =>
            [.. Enumerable.Range(0, count).Select(i => $"{new DateOnly(2027, 1, 1).AddDays(i * step):yyyy-MM-dd}")];
        foreach (var days in new[] { [], Days(61), ["2027-01-01", "2027-07-03"], ["2027-01-12", "2027-01-12"], ["1999-01-01"] })
            Assert.Equal(HttpStatusCode.BadRequest, (await g.Save(days)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Save(Weeks, start: "18:00", end: "18:00")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Save(Weeks, title: new('x', 201))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Save(Weeks, reason: new('x', 501))).StatusCode);
        foreach (var times in new object?[] { null, new object?[] { null } })
            foreach (var path in new[] { "check", "batch" })
                Assert.Equal(HttpStatusCode.BadRequest, (await g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/events/{path}",
                    new { id = Guid.NewGuid(), productionId = g.Production, type = "Rehearsal", title = "", venueId = (Guid?)null, note = "", contactIds = Array.Empty<Guid>(), times, overrideReason = "" })).StatusCode);
        Assert.Empty(await g.Events());
        Assert.Equal(HttpStatusCode.NoContent, (await g.Save(Days(60))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Save(["2027-01-01", "2027-07-02"])).StatusCode);
    }

    [Fact]
    public async Task The_total_of_an_organization_counts_all_of_them()
    {
        var g = await NewGroup();
        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"""
                INSERT INTO "ScheduledEvents" ("Id", "OrganizationId", "ProductionId", "Type", "StartsAt", "EndsAt", "IsCancelled")
                SELECT gen_random_uuid(), $1, $2, 'Rehearsal', '2030-01-01', '2030-01-02', false FROM generate_series(1, {EventEndpoints.MaxEvents - 2})
                """, connection) { Parameters = { new() { Value = g.Id }, new() { Value = g.Production } } };
            await command.ExecuteNonQueryAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await g.Save(Weeks)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Save(Weeks[..2])).StatusCode);
    }

    [Fact]
    public async Task Ids_from_elsewhere_are_refused_by_both()
    {
        var (g, other) = (await NewGroup(), await NewGroup());
        var stranger = await other.AddPerson("Foreign");
        var theirs = await other.AddVenue();
        foreach (var path in new[] { "check", "batch" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await g.Send(g.Admin, path, Weeks, production: other.Production)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await g.Send(g.Admin, path, Weeks, venue: theirs)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await g.Send(g.Admin, path, Weeks, contacts: [stranger])).StatusCode);
        }
        Assert.Empty(await g.Events());
    }

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Only_people_who_manage_the_schedule_can_repeat(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        var client = await factory.Join(g.Admin, g.Id, role);
        Assert.Equal(manages ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await g.Send(client, "check", Weeks)).StatusCode);
        Assert.Equal(manages ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden, (await g.Send(client, "batch", Weeks)).StatusCode);
    }

    private async Task<Group> NewGroup()
    {
        var admin = await factory.NewUser("Admin");
        var id = await admin.CreateOrganization();
        var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
            new { title = "Hamlet", description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
        return new(admin, id, (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id);
    }

    private record Group(HttpClient Admin, Guid Id, Guid Production)
    {
        public async Task<Guid> AddVenue()
        {
            var response = await Admin.PostAsJsonAsync($"/api/orgs/{Id}/venues", new { name = "Main Hall", address = "", note = "" });
            return (await response.Content.ReadFromJsonAsync<VenueResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task<Guid> AddPerson(string name)
        {
            var contact = await Admin.CreateContact(Id, name);
            Assert.Equal(HttpStatusCode.NoContent, (await Admin.PostAsJsonAsync($"/api/orgs/{Id}/productions/{Production}/team",
                new { contactId = contact, department = "Cast", jobTitle = (string?)null })).StatusCode);
            return contact;
        }

        public async Task Away(Guid contact, string day) =>
            Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsJsonAsync($"/api/orgs/{Id}/contacts/{contact}/unavailability",
                new { firstDay = day, lastDay = day, startTime = (string?)null, endTime = (string?)null, weekdays = Array.Empty<string>(), reason = (string?)null })).StatusCode);

        public Task<HttpResponseMessage> Send(
            HttpClient client, string path, string[] days, Guid? venue = null, Guid[]? contacts = null, string?[]? seen = null,
            string? reason = null, string start = "18:00", string end = "21:00", string? title = null, Guid? production = null,
            Guid? id = null) =>
            client.PostAsJsonAsync($"/api/orgs/{Id}/events/{path}", new
            {
                id = id ?? Guid.NewGuid(),
                productionId = production ?? Production,
                type = "Rehearsal",
                title,
                venueId = venue,
                note = (string?)null,
                contactIds = contacts ?? [],
                times = days.Select((day, i) => new { startsAt = $"{day}T{start}:00", endsAt = $"{day}T{end}:00", conflictsSeen = seen?[i] }),
                overrideReason = reason,
            });

        public Task<HttpResponseMessage> Save(
            string[] days, Guid? venue = null, Guid[]? contacts = null, string?[]? seen = null, string? reason = null,
            string start = "18:00", string end = "21:00", string? title = null) =>
            Send(Admin, "batch", days, venue, contacts, seen, reason, start, end, title);

        public async Task<List<EventCheckResponse>> Check(
            string[] days, Guid? venue = null, Guid[]? contacts = null, string start = "18:00", string end = "21:00")
        {
            var response = await Send(Admin, "check", days, venue, contacts, start: start, end: end);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<List<EventCheckResponse>>(OrganizationHelpers.Json))!;
        }

        public Task<List<EventResponse>> Events() =>
            Admin.Read<List<EventResponse>>($"/api/orgs/{Id}/events?from=2027-01-01&to=2027-02-01");
    }
}
