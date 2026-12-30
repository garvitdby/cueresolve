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

/// <summary>Who is called to an event, when people cannot come, and what happens when the two clash.</summary>
public class CallTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Override = "She agreed to come late";

    [Fact]
    public async Task People_in_the_team_are_called_and_taken_off()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi", "Cast", "Lights"); // Two departments, one call.
        var asha = await g.AddPerson("Asha");
        var id = await g.Create(calls: [ravi, asha, ravi]);
        Assert.Equal([("Asha", asha), ("Ravi", ravi)], (await g.Event()).Called.Select(c => (c.Name, c.ContactId!.Value)));

        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, calls: [asha])).StatusCode);
        Assert.Equal("Asha", Assert.Single((await g.Event()).Called).Name);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, calls: null)).StatusCode); // A page from before calls existed.
        Assert.Single((await g.Event()).Called);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, calls: [])).StatusCode);
        Assert.Empty((await g.Event()).Called);
    }

    [Fact]
    public async Task Only_people_in_the_team_can_be_called()
    {
        var g = await NewGroup();
        var other = await NewGroup();
        var stranger = await g.Admin.CreateContact(g.Id, "Stranger");
        foreach (var contact in new[] { stranger, await other.AddPerson("Foreign"), Guid.NewGuid() })
            Assert.Equal(HttpStatusCode.Conflict, (await g.Post(calls: [contact])).StatusCode);

        var ravi = await g.AddPerson("Ravi");
        var id = await g.Create(calls: [ravi]);
        var macbeth = await g.CreateProduction("Macbeth");
        Assert.Equal(HttpStatusCode.Conflict, (await g.Put(id, calls: [ravi], production: macbeth)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Put(id, calls: null, production: macbeth)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, calls: [], production: macbeth)).StatusCode);
    }

    [Fact]
    public async Task Someone_away_needs_a_reason_and_it_is_kept()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        await g.Away(ravi, "2027-01-12");

        var refused = await g.Post(calls: [ravi]);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = (await refused.Content.ReadFromJsonAsync<ConflictProblem>(OrganizationHelpers.Json))!;
        Assert.Equal("Ravi is not free at this time.", problem.Detail);
        Assert.Equal(new ConflictResponse(ravi, "Ravi", ConflictKind.Unavailable, null, null, null, null), Assert.Single(problem.Conflicts!));
        Assert.Equal(HttpStatusCode.Conflict, (await g.Post(calls: [ravi], overrideReason: "  ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Post(calls: [ravi], overrideReason: new('x', 501))).StatusCode);
        Assert.Empty(await g.Events());

        var id = await g.Create(calls: [ravi], overrideReason: Override);
        Assert.Equal((Override, 1), ((await g.Event()).OverrideReason, (await g.Event()).Conflicts!.Count));

        // Other details can change without giving it again. Moving it asks once more, and a free time clears it.
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, calls: [ravi], title: "Act 1")).StatusCode);
        Assert.Equal(Override, (await g.Event()).OverrideReason);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Put(id, "2027-01-12T19:00", "2027-01-12T21:00", [ravi])).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, "2027-01-13T19:00", "2027-01-13T21:00", [ravi])).StatusCode);
        Assert.Equal((null, 0), ((await g.Event()).OverrideReason, (await g.Event()).Conflicts!.Count));
    }

    [Fact]
    public async Task Weekly_and_part_day_absences_clash_only_when_they_overlap()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        await g.Away(ravi, "2027-01-01", null, "10:00:00", "16:00:00", ["Wednesday", "Tuesday"]);
        await g.Create("2027-01-12T16:00", "2027-01-12T18:00", [ravi]); // Back to back.
        await g.Create("2027-01-14T11:00", "2027-01-14T12:00", [ravi]); // A Thursday.
        var refused = await g.Post("2027-01-19T15:00", "2027-01-19T17:00", [ravi]);
        var conflict = Assert.Single((await refused.Content.ReadFromJsonAsync<ConflictProblem>(OrganizationHelpers.Json))!.Conflicts!);
        Assert.Equal((ConflictKind.Unavailable, new DateTime(2027, 1, 19, 10, 0, 0), new DateTime(2027, 1, 19, 16, 0, 0)),
            (conflict.Kind, conflict.StartsAt!.Value, conflict.EndsAt!.Value));
        Assert.Equal([DayOfWeek.Tuesday, DayOfWeek.Wednesday], Assert.Single(await g.AwayDates(ravi)).Weekdays);
    }

    [Fact]
    public async Task A_day_away_starts_at_midnight_in_the_organization()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        await g.Away(ravi, "2027-01-12");
        await g.Create("2027-01-11T22:00", "2027-01-12T00:00", [ravi]);
        await g.Create("2027-01-13T00:00", "2027-01-13T01:00", [ravi]);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Post("2027-01-12T00:00", "2027-01-12T01:00", [ravi])).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Post("2027-01-12T23:00", "2027-01-13T00:30", [ravi])).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Post("2027-01-11T23:00", "2027-01-12T00:30", [ravi])).StatusCode);
    }

    [Fact]
    public async Task Being_called_twice_at_once_is_a_conflict_until_one_is_cancelled()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var first = await g.Create(calls: [ravi]);
        await g.Create("2027-01-12T21:00", "2027-01-12T22:00", [ravi]); // Back to back.
        await g.Create(); // Overlaps, but nobody is called.

        var refused = await g.Post("2027-01-12T20:00", "2027-01-12T20:30", [ravi]);
        var conflict = Assert.Single((await refused.Content.ReadFromJsonAsync<ConflictProblem>(OrganizationHelpers.Json))!.Conflicts!);
        Assert.Equal(new ConflictResponse(ravi, "Ravi", ConflictKind.OtherEvent,
            new(2027, 1, 12, 18, 0, 0), new(2027, 1, 12, 21, 0, 0), "Hamlet", EventType.Rehearsal), conflict);

        await g.Cancel(first, true);
        await g.Create("2027-01-12T20:00", "2027-01-12T20:30", [ravi]);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(first, "2027-01-12T18:00", "2027-01-12T20:45", [ravi])).StatusCode); // Still cancelled.
        Assert.Equal(HttpStatusCode.Conflict, (await g.Cancel(first, false)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Cancel(first, false, Override)).StatusCode);
        var events = await g.Events();
        Assert.Equal(Override, events.Single(e => e.Id == first).OverrideReason);
        Assert.Equal(2, events.Count(e => e.Conflicts!.Count == 1)); // Both sides show it.
        await g.Cancel(first, true);
        Assert.Equal(Override, (await g.Events()).Single(e => e.Id == first).OverrideReason); // Offered again when restoring.
    }

    [Fact]
    public async Task Taking_someone_off_never_needs_a_reason()
    {
        var g = await NewGroup();
        var (ravi, asha) = (await g.AddPerson("Ravi"), await g.AddPerson("Asha"));
        var id = await g.Create(calls: [ravi, asha]);
        await g.Away(ravi, "2027-01-12");
        await g.Away(asha, "2027-01-12");
        Assert.Equal(2, (await g.Event()).Conflicts!.Count);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, calls: [asha])).StatusCode);
        Assert.Equal("Asha", Assert.Single((await g.Event()).Conflicts!).Name);
    }

    [Fact]
    public async Task Simultaneous_events_calling_one_person_give_one_success()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async i =>
            (await g.Post($"2027-01-12T18:0{i}", "2027-01-12T21:00", [ravi])).StatusCode));
        Assert.Single(results, HttpStatusCode.Created);
        Assert.Equal(4, results.Count(r => r == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Adding_dates_names_the_upcoming_events_they_affect()
    {
        var g = await NewGroup();
        var (member, contact) = await g.AddMember(OrganizationRole.Cast, "Meera");
        var day = DateTime.UtcNow.Date.AddDays(30);
        string At(int offset, string time) => $"{day.AddDays(offset):yyyy-MM-dd}T{time}";
        await g.Create("2026-01-05T18:00", "2026-01-05T21:00", [contact]); // Over.
        var affected = await g.Create(At(0, "18:00"), At(0, "21:00"), [contact]);
        await g.Create(At(1, "18:00"), At(1, "21:00"), [contact]);
        await g.Cancel(await g.Create(At(0, "10:00"), At(0, "11:00"), [contact]), true);

        var response = await member.PostAsJsonAsync($"/api/orgs/{g.Id}/unavailability", Dates($"{day:yyyy-MM-dd}", $"{day:yyyy-MM-dd}"));
        var added = (await response.Content.ReadFromJsonAsync<UnavailabilityAddedResponse>(OrganizationHelpers.Json))!;
        Assert.Equal(new AffectedEventResponse(affected, "Hamlet", EventType.Rehearsal, day.AddHours(18), day.AddHours(21)),
            Assert.Single(added.AffectedEvents));
    }

    [Fact]
    public async Task Reasons_stay_with_the_person_and_conflicts_with_the_schedulers()
    {
        var g = await NewGroup();
        var (meera, contact) = await g.AddMember(OrganizationRole.Cast, "Meera");
        var own = $"/api/orgs/{g.Id}/unavailability";
        await meera.PostAsJsonAsync(own, Dates("2027-01-12", "2027-01-12", reason: "secret-surgery"));
        await g.Create(calls: [contact], overrideReason: "secret-override");
        Assert.Contains("secret-surgery", await meera.GetStringAsync(own));

        foreach (var role in Enum.GetValues<OrganizationRole>())
        {
            var client = await factory.Join(g.Admin, g.Id, role);
            var manages = role is OrganizationRole.Admin or OrganizationRole.ProductionManager or OrganizationRole.StageManager;
            var dates = await client.GetAsync($"/api/orgs/{g.Id}/contacts/{contact}/unavailability");
            Assert.Equal(manages ? HttpStatusCode.OK : HttpStatusCode.Forbidden, dates.StatusCode);
            var events = await client.GetStringAsync($"/api/orgs/{g.Id}/events?from=2027-01-01&to=2027-02-01");
            var production = await client.GetStringAsync($"/api/orgs/{g.Id}/productions/{g.Production}");
            Assert.DoesNotContain("secret-surgery", await dates.Content.ReadAsStringAsync() + events + await client.GetStringAsync(own));
            Assert.Contains("Meera", events);
            Assert.Equal(manages, events.Contains("secret-override"));
            Assert.Equal(manages, events.Contains("Unavailable"));
            Assert.Equal(manages, events.Contains(contact.ToString()));
            Assert.Equal(manages, production.Contains(contact.ToString()));
        }

        // The person called sees that they are, but not that their dates clash.
        var seen = Assert.Single(await meera.Read<List<EventResponse>>($"/api/orgs/{g.Id}/events?from=2027-01-01&to=2027-02-01"));
        Assert.Equal((true, null, null), (Assert.Single(seen.Called).IsYou, seen.Conflicts, seen.OverrideReason));

        var log = await g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity");
        Assert.DoesNotContain("secret", log);
        Assert.Contains("UnavailabilityAdded", log);
    }

    [Fact]
    public async Task My_schedule_holds_only_my_own_calls_from_today_on()
    {
        var g = await NewGroup();
        var (meera, contact) = await g.AddMember(OrganizationRole.Cast, "Meera");
        var ravi = await g.AddPerson("Ravi");
        var url = $"/api/orgs/{g.Id}/my-schedule";
        Assert.Empty((await meera.Read<MyScheduleResponse>(url)).Events);

        var today = DateTime.UtcNow.AddHours(5.5).Date; // The day in India.
        string At(int offset, string time) => $"{today.AddDays(offset):yyyy-MM-dd}T{time}";
        await g.Create(At(-1, "10:00"), At(-1, "11:00"), [contact]);
        await g.Create(At(2, "10:00"), At(2, "11:00"), [ravi]);
        var cancelled = await g.Create(At(3, "10:00"), At(3, "11:00"), [contact]);
        await g.Cancel(cancelled, true);
        var later = await g.Create(At(200, "10:00"), At(200, "11:00"), [contact, ravi]);
        var early = await g.Create(At(0, "00:00"), At(0, "00:01"), [contact]);
        await g.Away(contact, At(200, "")[..10]);

        var mine = await meera.Read<MyScheduleResponse>(url);
        Assert.Equal([early, cancelled, later], mine.Events.Select(e => e.Id));
        Assert.Equal((false, true), (mine.HasMore, mine.Events[1].IsCancelled));
        // The same rules as in the calendar.
        Assert.All(mine.Events, e => Assert.Equal((null, null), (e.Conflicts, e.OverrideReason)));
        Assert.All(mine.Events.SelectMany(e => e.Called), c => Assert.Null(c.ContactId));
        Assert.Empty((await g.Admin.Read<MyScheduleResponse>(url)).Events);

        // It follows the person to the contact that is kept.
        Assert.Equal(HttpStatusCode.NoContent, await g.Admin.Merge(g.Id, contact, ravi));
        Assert.Equal(4, (await meera.Read<MyScheduleResponse>(url)).Events.Count);
    }

    [Fact]
    public async Task A_long_schedule_shows_the_first_events_and_says_there_are_more()
    {
        var g = await NewGroup();
        var (meera, contact) = await g.AddMember(OrganizationRole.Cast, "Meera");
        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"""
                WITH added AS (
                    INSERT INTO "ScheduledEvents" ("Id", "OrganizationId", "ProductionId", "Type", "StartsAt", "EndsAt", "IsCancelled")
                    SELECT gen_random_uuid(), $1, $2, 'Rehearsal', now() + n * interval '1 day', now() + n * interval '1 day' + interval '1 hour', false
                    FROM generate_series(1, {EventEndpoints.MaxOwnEvents + 1}) n RETURNING "Id")
                INSERT INTO "EventCalls" ("Id", "OrganizationId", "EventId", "ContactId") SELECT gen_random_uuid(), $1, "Id", $3 FROM added
                """, connection) { Parameters = { new() { Value = g.Id }, new() { Value = g.Production }, new() { Value = contact } } };
            await command.ExecuteNonQueryAsync();
        }
        var mine = await meera.Read<MyScheduleResponse>($"/api/orgs/{g.Id}/my-schedule");
        Assert.Equal((EventEndpoints.MaxOwnEvents, true), (mine.Events.Count, mine.HasMore));
        Assert.Equal(mine.Events.OrderBy(e => e.StartsAt), mine.Events);
        Assert.True(mine.Events[0].StartsAt < DateTime.UtcNow.AddDays(2));
    }

    [Theory]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Everyone_keeps_their_own_dates_and_schedulers_those_of_others(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        var (client, _) = await g.AddMember(role, "Meera");
        var ravi = await g.AddPerson("Ravi");
        var theirs = await g.Away(ravi, "2027-01-12");
        var (own, others) = ($"/api/orgs/{g.Id}/unavailability", $"/api/orgs/{g.Id}/contacts/{ravi}/unavailability");

        var response = await client.PostAsJsonAsync(own, Dates("2027-01-12", "2027-01-13"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var mine = (await response.Content.ReadFromJsonAsync<UnavailabilityAddedResponse>(OrganizationHelpers.Json))!.Id;
        Assert.Equal(mine, Assert.Single(await client.Read<List<UnavailabilityResponse>>(own)).Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{own}/{theirs}")).StatusCode); // Not through their own list.

        HttpStatusCode Expect(HttpStatusCode success) => manages ? success : HttpStatusCode.Forbidden;
        Assert.Equal(Expect(HttpStatusCode.BadRequest),
            (await client.PostAsJsonAsync(others, Dates("2027-01-12", "2027-01-12", reason: "gossip"))).StatusCode);
        Assert.Equal(Expect(HttpStatusCode.Created), (await client.PostAsJsonAsync(others, Dates("2027-01-14", "2027-01-14"))).StatusCode);
        Assert.Equal(Expect(HttpStatusCode.NotFound), (await client.DeleteAsync($"{others}/{mine}")).StatusCode);
        Assert.Equal(Expect(HttpStatusCode.NoContent), (await client.DeleteAsync($"{others}/{theirs}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{own}/{mine}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{own}/{mine}")).StatusCode);
    }

    [Fact]
    public async Task Another_organizations_people_are_not_found()
    {
        var (victim, attacker) = (await NewGroup(), await NewGroup());
        var ravi = await victim.AddPerson("Ravi");
        var dates = await victim.Away(ravi, "2027-01-12");
        var url = $"/api/orgs/{attacker.Id}/contacts/{ravi}/unavailability";
        Assert.Empty(await attacker.Admin.Read<List<UnavailabilityResponse>>(url));
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.Admin.PostAsJsonAsync(url, Dates("2027-01-12", "2027-01-12"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await attacker.Admin.DeleteAsync($"{url}/{dates}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await attacker.Admin.DeleteAsync($"/api/orgs/{attacker.Id}/unavailability/{dates}")).StatusCode);
        Assert.Single(await victim.AwayDates(ravi));
    }

    [Theory]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":null,"startTime":null,"endTime":null,"weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":"2027-01-11","startTime":null,"endTime":null,"weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"1999-01-12","lastDay":"2027-01-12","startTime":null,"endTime":null,"weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":"9999-12-31","startTime":null,"endTime":null,"weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":"2027-01-12","startTime":"10:00:00","endTime":null,"weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":"2027-01-12","startTime":null,"endTime":"10:00:00","weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":"2027-01-12","startTime":"10:00:00","endTime":"10:00:00","weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":"2027-01-13","startTime":"10:00:00","endTime":"11:00:00","weekdays":[],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":"2027-01-14","startTime":null,"endTime":null,"weekdays":["Monday"],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":null,"startTime":null,"endTime":null,"weekdays":["Someday"],"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12","lastDay":null,"startTime":null,"endTime":null,"weekdays":null,"reason":null}""")]
    [InlineData("""{"firstDay":"2027-01-12"}""")]
    public async Task Impossible_dates_are_refused(string body)
    {
        var g = await NewGroup();
        var response = await g.Admin.PostAsync($"/api/orgs/{g.Id}/unavailability",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Entries_are_limited()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var url = $"/api/orgs/{g.Id}/unavailability";
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Admin.PostAsJsonAsync(url, Dates("2027-01-12", "2027-01-12", reason: new('x', 201)))).StatusCode);
        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($$"""
                INSERT INTO "Unavailabilities" ("Id", "OrganizationId", "ContactId", "FirstDay", "LastDay", "Weekdays")
                SELECT gen_random_uuid(), $1, $2, '2027-01-12', '2027-01-12', '{}' FROM generate_series(1, {{UnavailabilityEndpoints.MaxPerPerson - 1}})
                """, connection) { Parameters = { new() { Value = g.Id }, new() { Value = ravi } } };
            await command.ExecuteNonQueryAsync();
        }
        await g.Away(ravi, "2027-01-12");
        Assert.Equal(HttpStatusCode.Conflict,
            (await g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/contacts/{ravi}/unavailability", Dates("2027-01-12", "2027-01-12"))).StatusCode);
    }

    [Fact]
    public async Task Merging_moves_calls_and_dates_once()
    {
        var g = await NewGroup();
        var (kept, duplicate) = (await g.AddPerson("Ravi"), await g.AddPerson("Ravi K"));
        await g.Create("2027-01-12T10:00", "2027-01-12T11:00", [kept, duplicate]);
        await g.Create("2027-01-13T10:00", "2027-01-13T11:00", [duplicate]);
        await g.Away(kept, "2027-01-20");
        await g.Away(duplicate, "2027-01-21");

        Assert.Equal(HttpStatusCode.NoContent, await g.Admin.Merge(g.Id, kept, duplicate));
        Assert.All(await g.Events(), e => Assert.Equal(kept, Assert.Single(e.Called).ContactId));
        Assert.Equal([new(2027, 1, 20), new(2027, 1, 21)], (await g.AwayDates(kept)).Select(u => u.FirstDay));
    }

    [Fact]
    public async Task Deleting_a_contact_takes_their_calls_and_dates()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        await g.Create(calls: [ravi]);
        await g.Away(ravi, "2027-01-20");
        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/contacts/{ravi}")).StatusCode);
        Assert.Empty((await g.Event()).Called);
        Assert.Empty(await g.AwayDates(ravi));
    }

    [Fact]
    public async Task Leaving_the_whole_team_clears_future_calls_only()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi", "Cast", "Lights");
        var past = await g.Create("2026-01-12T18:00", "2026-01-12T21:00", [ravi]);
        await g.Create("2032-01-12T18:00", "2032-01-12T21:00", [ravi]);
        var macbeth = await g.CreateProduction("Macbeth");
        await g.AddToTeam(macbeth, ravi, "Cast");
        await g.Create("2032-01-14T18:00", "2032-01-14T21:00", [ravi], macbeth);
        async Task<string> Called(string year) =>
            string.Join(",", (await g.Events($"{year}-01-01", $"{year}-02-01")).Select(e => e.Called.Count));

        var entries = (await g.Admin.Read<ProductionDetailResponse>($"/api/orgs/{g.Id}/productions/{g.Production}")).Team;
        await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{g.Production}/team/{entries[0].Id}");
        Assert.Equal("1,1", await Called("2032")); // Still in the other department.
        await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{g.Production}/team/{entries[1].Id}");
        Assert.Equal("0,1", await Called("2032"));
        Assert.Equal("1", await Called("2026"));

        // The past event can still be edited with them on it.
        Assert.Equal(HttpStatusCode.NoContent,
            (await g.Put(past, "2026-01-12T18:00", "2026-01-12T21:00", [ravi], title: "First read")).StatusCode);
    }

    [Fact]
    public async Task Changing_calls_and_dates_is_recorded()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var id = await g.Create();
        await g.Put(id, calls: []); // Nothing changes.
        await g.Put(id, calls: [ravi]);
        await g.Put(id, calls: [ravi]); // Nothing changes.
        var away = await g.Away(ravi, "2027-01-20");
        await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/contacts/{ravi}/unavailability/{away}");
        var log = (await g.Admin.Read<ActivityPageResponse>($"/api/orgs/{g.Id}/activity")).Entries.Take(4);
        Assert.Equal(
        [
            (ActivityAction.UnavailabilityRemoved, "Ravi"), (ActivityAction.UnavailabilityAdded, "Ravi"),
            (ActivityAction.EventChanged, null), (ActivityAction.EventScheduled, null),
        ], log.Select(e => (e.Action, e.Subject)));
    }

    [Fact]
    public async Task Reasons_go_when_the_person_leaves()
    {
        var g = await NewGroup();
        var (ravi, left) = await g.AddMember(OrganizationRole.Cast, "Ravi");
        var own = $"/api/orgs/{g.Id}/unavailability";
        await ravi.PostAsJsonAsync(own, Dates("2027-01-12", "2027-01-12", reason: "secret-surgery"));
        await ravi.DeleteAsync($"/api/orgs/{g.Id}/members/me");

        var mine = (await g.Admin.Contacts(g.Id)).Single(c => c.Name == "Admin").Id;
        Assert.Equal(HttpStatusCode.NoContent, await g.Admin.Merge(g.Id, mine, left));
        Assert.Equal((new DateOnly(2027, 1, 12), null),
            Assert.Single((await g.Admin.Read<List<UnavailabilityResponse>>(own)).Select(u => (u.FirstDay, u.Reason))));
    }

    [Fact]
    public async Task A_reason_never_covers_a_later_conflict()
    {
        var g = await NewGroup();
        var (ravi, asha) = (await g.AddPerson("Ravi"), await g.AddPerson("Asha"));
        var away = await g.Away(ravi, "2027-01-12");
        await g.Create(calls: [ravi, asha], overrideReason: Override);
        await g.Away(asha, "2027-01-12");
        Assert.Equal([("Asha", false), ("Ravi", true)], (await g.Event()).Conflicts!.Select(c => (c.Name, c.IsOverridden)));
        Assert.Equal(Override, (await g.Event()).OverrideReason);

        await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/contacts/{ravi}/unavailability/{away}");
        Assert.Equal(("Asha", false), Assert.Single((await g.Event()).Conflicts!.Select(c => (c.Name, c.IsOverridden))));
        Assert.Null((await g.Event()).OverrideReason);
    }

    [Fact]
    public async Task Moving_a_past_event_ahead_does_not_bring_back_who_left()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var past = await g.Create("2026-01-12T18:00", "2026-01-12T21:00", [ravi]);
        var entry = Assert.Single((await g.Admin.Read<ProductionDetailResponse>($"/api/orgs/{g.Id}/productions/{g.Production}")).Team);
        await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{g.Production}/team/{entry.Id}");
        Assert.Equal(HttpStatusCode.Conflict, (await g.Put(past, "2032-01-12T18:00", "2032-01-12T21:00", [ravi])).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Put(past, "2032-01-12T18:00", "2032-01-12T21:00")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(past, "2026-01-13T18:00", "2026-01-13T21:00", [ravi])).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(past, "2032-01-12T18:00", "2032-01-12T21:00", [])).StatusCode);
    }

    [Fact]
    public async Task Migration_keeps_existing_events()
    {
        var connection = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "before_calls" }.ConnectionString;
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("AddSchedule");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "Organizations" ("Id", "Name", "TimeZone", "CreatedAt")
            VALUES ('00000000-0000-0000-0000-00000000000a', 'A', 'Asia/Kolkata', now());
            INSERT INTO "Productions" ("Id", "OrganizationId", "Title", "Status", "CreatedAt")
            VALUES ('00000000-0000-0000-0000-00000000000b', '00000000-0000-0000-0000-00000000000a', 'Hamlet', 'Planning', now());
            INSERT INTO "ScheduledEvents" ("Id", "OrganizationId", "ProductionId", "Type", "Title", "StartsAt", "EndsAt", "IsCancelled")
            VALUES (gen_random_uuid(), '00000000-0000-0000-0000-00000000000a', '00000000-0000-0000-0000-00000000000b',
                'Rehearsal', 'Act 1', '2027-01-12 18:00+05:30', '2027-01-12 21:00+05:30', false);
            """);
        await migrator.MigrateAsync();
        var kept = Assert.Single(await db.ScheduledEvents.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(("Act 1", null), (kept.Title, kept.OverrideReason));
    }

    private static object Dates(
        string firstDay, string? lastDay, string? startTime = null, string? endTime = null, string[]? weekdays = null,
        string? reason = null) => new { firstDay, lastDay, startTime, endTime, weekdays = weekdays ?? [], reason };

    private async Task<Group> NewGroup()
    {
        var admin = await factory.NewUser("Admin");
        var group = new Group(factory, admin, await admin.CreateOrganization());
        group.Production = await group.CreateProduction("Hamlet");
        return group;
    }

    private class Group(ApiFactory factory, HttpClient admin, Guid id)
    {
        public HttpClient Admin => admin;
        public Guid Id => id;
        public Guid Production { get; set; }

        public async Task<Guid> CreateProduction(string title)
        {
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
                new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task AddToTeam(Guid production, Guid contactId, string department) =>
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/orgs/{id}/productions/{production}/team",
                new { contactId, department, jobTitle = (string?)null })).StatusCode);

        public async Task<Guid> AddPerson(string name, params string[] departments)
        {
            var contact = await admin.CreateContact(id, name);
            foreach (var department in departments.DefaultIfEmpty("Cast")) await AddToTeam(Production, contact, department);
            return contact;
        }

        public async Task<(HttpClient Client, Guid Contact)> AddMember(OrganizationRole role, string name)
        {
            var client = await factory.Join(admin, id, role, name);
            var contact = (await admin.Contacts(id)).Single(c => c.Name == name).Id;
            await AddToTeam(Production, contact, "Cast");
            return (client, contact);
        }

        private object Body(string startsAt, string endsAt, Guid[]? contactIds, Guid? production, string? title, string? overrideReason) => new
        {
            productionId = production ?? Production,
            type = "Rehearsal",
            title,
            startsAt = $"{startsAt}:00",
            endsAt = $"{endsAt}:00",
            venueId = (Guid?)null,
            note = (string?)null,
            contactIds,
            overrideReason,
        };

        public Task<HttpResponseMessage> Post(
            string startsAt = "2027-01-12T18:00", string endsAt = "2027-01-12T21:00", Guid[]? calls = null, Guid? production = null,
            string? overrideReason = null) =>
            admin.PostAsJsonAsync($"/api/orgs/{id}/events", Body(startsAt, endsAt, calls, production, null, overrideReason));

        public async Task<Guid> Create(
            string startsAt = "2027-01-12T18:00", string endsAt = "2027-01-12T21:00", Guid[]? calls = null, Guid? production = null,
            string? overrideReason = null)
        {
            var response = await Post(startsAt, endsAt, calls, production, overrideReason);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<EventResponse>(OrganizationHelpers.Json))!.Id;
        }

        public Task<HttpResponseMessage> Put(
            Guid scheduled, string startsAt = "2027-01-12T18:00", string endsAt = "2027-01-12T21:00", Guid[]? calls = null,
            Guid? production = null, string? title = null) =>
            admin.PutAsJsonAsync($"/api/orgs/{id}/events/{scheduled}", Body(startsAt, endsAt, calls, production, title, null));

        public Task<HttpResponseMessage> Cancel(Guid scheduled, bool isCancelled, string? overrideReason = null) =>
            admin.PutAsJsonAsync($"/api/orgs/{id}/events/{scheduled}/cancellation", new { isCancelled, overrideReason });

        public Task<List<EventResponse>> Events(string from = "2027-01-01", string to = "2027-02-01") =>
            admin.Read<List<EventResponse>>($"/api/orgs/{id}/events?from={from}&to={to}");

        public async Task<EventResponse> Event() => Assert.Single(await Events());

        public async Task<Guid> Away(
            Guid contact, string firstDay, string? lastDay = "", string? startTime = null, string? endTime = null, string[]? weekdays = null)
        {
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/contacts/{contact}/unavailability",
                Dates(firstDay, lastDay == "" ? firstDay : lastDay, startTime, endTime, weekdays));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<UnavailabilityAddedResponse>(OrganizationHelpers.Json))!.Id;
        }

        public Task<List<UnavailabilityResponse>> AwayDates(Guid contact) =>
            admin.Read<List<UnavailabilityResponse>>($"/api/orgs/{id}/contacts/{contact}/unavailability");
    }
}
