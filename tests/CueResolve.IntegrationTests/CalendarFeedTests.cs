using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.IntegrationTests;

/// <summary>The private link that shows a member's own events in a phone calendar.</summary>
public class CalendarFeedTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task It_holds_only_your_own_calls_and_nothing_about_others()
    {
        var g = await NewGroup();
        var ravi = await g.Admin.CreateContact(g.Id, "Ravi");
        await g.AddToTeam(ravi);
        var venue = await Created(await g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/venues", new { name = "Black Box", address = "MG Road", note = "Key at gate 9" }));
        await g.Away(g.Contact);
        await g.AddEvent("Act 1", 5, [g.Contact, ravi], venue, "Bring scripts", "Private override");
        await g.AddEvent("Only Ravi", 6, [ravi]);
        await g.Cancel(await g.AddEvent("Called off", 7, [g.Contact]));
        await g.AddEvent("Last week", -7, [g.Contact]);
        await g.AddEvent("Long ago", -CalendarFeedEndpoints.DaysBack - 2, [g.Contact]);

        var response = await Open(await Link(g.Meera, g.Id));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/calendar", response.Content.Headers.ContentType!.MediaType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal("noindex", Assert.Single(response.Headers.GetValues("X-Robots-Tag")));

        var file = (await response.Content.ReadAsStringAsync()).Replace("\r\n ", "");
        Assert.Contains("X-WR-CALNAME:Asmita\r\n", file);
        Assert.Contains("SUMMARY:Hamlet: rehearsal (Act 1)\r\n", file);
        Assert.Contains("LOCATION:Black Box\\, MG Road\r\n", file);
        Assert.Contains("DESCRIPTION:Bring scripts\r\n", file);
        Assert.Contains("SUMMARY:Cancelled: Hamlet: rehearsal (Called off)\r\n", file);
        Assert.Contains("(Last week)", file);
        foreach (var hidden in new[] { "Only Ravi", "Ravi", "Meera", "Long ago", "Private override", "gate 9" })
            Assert.DoesNotContain(hidden, file);
    }

    [Theory]
    [InlineData(OrganizationRole.Admin)]
    [InlineData(OrganizationRole.StageManager)]
    [InlineData(OrganizationRole.BoxOffice)]
    [InlineData(OrganizationRole.Crew)]
    public async Task Every_role_gets_its_own_link(OrganizationRole role)
    {
        var g = await NewGroup();
        var client = role == OrganizationRole.Admin ? g.Admin : await factory.Join(g.Admin, g.Id, role, "Sam");
        await g.AddEvent("Act 1", 5, [g.Contact]);
        var token = await Link(client, g.Id);
        Assert.DoesNotContain("BEGIN:VEVENT", await File(token)); // Managers see everything in the app, not here.
        Assert.NotNull((await Status(client, g.Id)).CreatedAt);
        Assert.Null((await Status(g.Meera, g.Id)).CreatedAt);
    }

    [Fact]
    public async Task A_replaced_or_turned_off_link_stops_at_once()
    {
        var g = await NewGroup();
        var first = await Link(g.Meera, g.Id);
        await File(first); // Now there is a copy in memory.
        var second = await Link(g.Meera, g.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await Open(first)).StatusCode);
        await File(second);

        Assert.Equal(HttpStatusCode.NoContent, (await g.Meera.DeleteAsync($"/api/orgs/{g.Id}/calendar-feed")).StatusCode);
        Assert.Null((await Status(g.Meera, g.Id)).CreatedAt);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Meera.DeleteAsync($"/api/orgs/{g.Id}/calendar-feed")).StatusCode);

        var answers = new List<string>();
        foreach (var token in new[] { first, second, LinkToken.New(), "", new string('x', 3000) })
        {
            var response = await Open(token);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            answers.Add(System.Text.RegularExpressions.Regex.Replace(await response.Content.ReadAsStringAsync(), "\"traceId\":\"[^\"]*\"", ""));
        }
        Assert.Single(answers.Distinct());
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateProxiedClient().GetAsync("/api/calendar.ics")).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_ends_when_the_person_leaves_or_is_removed(bool leaves)
    {
        var g = await NewGroup();
        var token = await Link(g.Meera, g.Id);
        await File(token);
        var ended = leaves
            ? await g.Meera.DeleteAsync($"/api/orgs/{g.Id}/members/me")
            : await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/members/{await g.Meera.OwnMemberId(g.Id)}");
        Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Open(token)).StatusCode);

        // Coming back does not bring the old link back.
        Assert.Equal(HttpStatusCode.OK, await g.Meera.Accept((await g.Admin.CreateInvite(g.Id, OrganizationRole.Cast)).Token));
        Assert.Equal(HttpStatusCode.NotFound, (await Open(token)).StatusCode);
        Assert.Null((await Status(g.Meera, g.Id)).CreatedAt);
    }

    [Fact]
    public async Task Someone_who_may_not_leave_keeps_their_link()
    {
        var g = await NewGroup();
        var token = await Link(g.Admin, g.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/members/me")).StatusCode);
        await File(token);
    }

    [Fact]
    public async Task Each_organization_has_its_own_link()
    {
        var (one, two) = (await NewGroup(), await NewGroup());
        Assert.Equal(HttpStatusCode.OK, await one.Meera.Accept((await two.Admin.CreateInvite(two.Id, OrganizationRole.Cast)).Token));
        await one.AddEvent("In one", 5, [one.Contact]);
        var (first, second) = (await Link(one.Meera, one.Id), await Link(one.Meera, two.Id));
        Assert.Contains("In one", await File(first));
        Assert.DoesNotContain("In one", await File(second));

        Assert.Equal(HttpStatusCode.Forbidden, (await one.Admin.PostAsync($"/api/orgs/{two.Id}/calendar-feed", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await one.Meera.DeleteAsync($"/api/orgs/{two.Id}/calendar-feed")).StatusCode);
        await File(first);
    }

    [Fact]
    public async Task Answers_are_kept_in_memory_so_the_database_can_sleep()
    {
        var g = await NewGroup();
        var token = await Link(g.Meera, g.Id);
        var before = await File(token);
        await g.AddEvent("Act 1", 5, [g.Contact]);
        Assert.Equal(before, await File(token));
        factory.Services.GetRequiredService<CalendarFeedCache>().Forget(LinkToken.Hash(token));
        Assert.Contains("Act 1", await File(token));
    }

    [Fact]
    public async Task A_change_that_fails_or_runs_twice_still_forgets_every_link_it_ended()
    {
        using var cache = new CalendarFeedCache();
        foreach (var hash in new[] { "first", "second", "other" }) cache.Keep(hash, [1]);
        await Assert.ThrowsAsync<OperationCanceledException>(() => cache.ForgetAfter<bool>(ended =>
        {
            ended.Add("first"); // Saved, but the answer was lost, so it ran again.
            ended.Add("second");
            throw new OperationCanceledException();
        }));
        Assert.Equal((false, false, true), (cache.TryGet("first", out _), cache.TryGet("second", out _), cache.TryGet("other", out _)));
    }

    [Fact]
    public async Task The_page_can_tell_which_link_is_in_use()
    {
        var g = await NewGroup();
        var url = $"/api/orgs/{g.Id}/calendar-feed";
        var made = (await (await g.Meera.PostAsync(url, null)).Content.ReadFromJsonAsync<CreatedCalendarFeedResponse>())!;
        Assert.Equal(made.Id, (await Status(g.Meera, g.Id)).Id);
        await Link(g.Meera, g.Id);
        Assert.NotEqual(made.Id, (await Status(g.Meera, g.Id)).Id);
    }

    [Fact]
    public async Task It_follows_the_person_to_a_merged_contact()
    {
        var g = await NewGroup();
        var ravi = await g.Admin.CreateContact(g.Id, "Ravi");
        await g.AddToTeam(ravi);
        await g.AddEvent("From the other contact", 5, [ravi]);
        Assert.Equal(HttpStatusCode.NoContent, await g.Admin.Merge(g.Id, g.Contact, ravi));
        Assert.Contains("From the other contact", await File(await Link(g.Meera, g.Id)));
    }

    [Fact]
    public async Task Two_requests_at_once_leave_one_working_link()
    {
        var g = await NewGroup();
        var tokens = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Link(g.Meera, g.Id)));
        var statuses = await Task.WhenAll(tokens.Select(async token => (await Open(token)).StatusCode));
        Assert.Single(statuses, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_a_hash_is_stored()
    {
        var g = await NewGroup();
        var token = await Link(g.Meera, g.Id);
        await using var scope = factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().CalendarFeeds
            .IgnoreQueryFilters([AppDbContext.TenantFilter]).Where(f => f.OrganizationId == g.Id).Select(f => f.TokenHash).SingleAsync();
        Assert.Equal(LinkToken.Hash(token), stored);
    }

    private Task<HttpResponseMessage> Open(string token) =>
        factory.CreateProxiedClient().GetAsync($"/api/calendar.ics?key={token}");

    private async Task<string> File(string token)
    {
        var response = await Open(token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<string> Link(HttpClient client, Guid organization)
    {
        var response = await client.PostAsync($"/api/orgs/{organization}/calendar-feed", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedCalendarFeedResponse>())!.Token;
    }

    private static Task<CalendarFeedResponse> Status(HttpClient client, Guid organization) =>
        client.Read<CalendarFeedResponse>($"/api/orgs/{organization}/calendar-feed");

    private static async Task<Guid> Created(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Identified>())!.Id;
    }

    private record Identified(Guid Id);

    /// <summary>A group with a production, and Meera in its cast.</summary>
    private async Task<Group> NewGroup()
    {
        var admin = await factory.NewUser("Asha");
        var id = await admin.CreateOrganization();
        var production = await Created(await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
            new { title = "Hamlet", description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null }));
        var meera = await factory.Join(admin, id, OrganizationRole.Cast, "Meera");
        var group = new Group(admin, meera, id, production, (await admin.Contacts(id)).Single(c => c.Name == "Meera").Id);
        await group.AddToTeam(group.Contact);
        return group;
    }

    private record Group(HttpClient Admin, HttpClient Meera, Guid Id, Guid Production, Guid Contact)
    {
        private static string Day(int offset) => $"{DateTime.UtcNow.AddDays(offset):yyyy-MM-dd}";

        public async Task AddToTeam(Guid contactId) =>
            Assert.Equal(HttpStatusCode.NoContent, (await Admin.PostAsJsonAsync(
                $"/api/orgs/{Id}/productions/{Production}/team", new { contactId, department = "Cast", jobTitle = (string?)null })).StatusCode);

        public async Task Away(Guid contact) =>
            await Created(await Admin.PostAsJsonAsync($"/api/orgs/{Id}/contacts/{contact}/unavailability", new
            {
                firstDay = Day(5),
                lastDay = Day(5),
                startTime = (string?)null,
                endTime = (string?)null,
                weekdays = Array.Empty<string>(),
                reason = (string?)null,
            }));

        public async Task<Guid> AddEvent(
            string title, int day, Guid[] contactIds, Guid? venueId = null, string? note = null, string? overrideReason = null) =>
            await Created(await Admin.PostAsJsonAsync($"/api/orgs/{Id}/events", new
            {
                productionId = Production,
                type = "Rehearsal",
                title,
                startsAt = $"{Day(day)}T10:00:00",
                endsAt = $"{Day(day)}T11:00:00",
                venueId,
                note,
                contactIds,
                overrideReason,
            }));

        public async Task Cancel(Guid scheduled) =>
            Assert.Equal(HttpStatusCode.NoContent, (await Admin.PutAsJsonAsync(
                $"/api/orgs/{Id}/events/{scheduled}/cancellation", new { isCancelled = true, overrideReason = (string?)null })).StatusCode);
    }
}
