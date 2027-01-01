using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Productions;
using CueResolve.Api.Scheduling;
using CueResolve.Api.Scripts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Domain.Scheduling;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CueResolve.IntegrationTests;

/// <summary>The call sheet of an event, the links that share it, and who says they come.</summary>
public class CallSheetTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Start = "2030-01-12T18:00";
    private const string End = "2030-01-12T21:00";

    [Fact]
    public async Task The_sheet_says_who_comes_when_as_whom()
    {
        var g = await NewGroup();
        var version = await g.Publish("Scene 1\n\nRam: Who is there?\n\nScene 2\n\nसीता: Me.");
        var heading = (await g.Admin.Read<CastingResponse>($"{g.ProductionUrl}/casting")).Scenes[1].Id!.Value;
        await g.Cast("Ram", g.Asha, CastingPart.Understudy);
        await g.Cast("सीता", g.Asha, CastingPart.Main);
        await g.Ok(g.Put(callTimes: [new(g.Asha, 30)], scenes: [new(null, heading, 30)]));

        var sheet = (await g.Sheet()).Sheet;
        Assert.Equal(("Hamlet", "Bring water", "Main Hall", "12 Mall Road"), (sheet.ProductionTitle, sheet.Note, sheet.VenueName, sheet.VenueAddress));
        Assert.Equal(new CallSheetSceneResponse(null, "Scene 2", new DateTime(2030, 1, 12, 18, 30, 0)), Assert.Single(sheet.Scenes));
        Assert.Equal(["Ravi", "Asha"], sheet.People.Select(p => p.Name)); // Who comes first is first.
        Assert.Equal(new DateTime(2030, 1, 12, 18, 30, 0), sheet.People[1].StartsAt);
        Assert.Equal([new("सीता", CastingPart.Main), new("Ram", CastingPart.Understudy)], sheet.People[1].Characters);
        Assert.Equal([Department.Lights], sheet.People[0].Departments);
        Assert.NotEqual(Guid.Empty, version);
    }

    [Fact]
    public async Task A_link_shows_the_sheet_without_anything_private()
    {
        var g = await NewGroup();
        await g.Ok(g.Admin.PutAsJsonAsync($"/api/orgs/{g.Id}/contacts/{g.Ravi}",
            new { name = "Ravi", phone = "98765 43210", email = "ravi@example.com", tags = Array.Empty<string>(), note = "Private note" }));
        await g.Ok(g.ReplyFor(g.Ravi, CallReply.Declined));
        var token = await g.Share();

        var response = await Open(token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("noindex", response.Headers.GetValues("X-Robots-Tag").Single());
        Assert.True(response.Headers.CacheControl!.NoStore);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("Ravi", text);
        foreach (var secret in new[] { "43210", "ravi@example.com", "Private note", "Declined", "reply", "conflicts", "overrideReason", g.Ravi.ToString(), g.Asha.ToString() })
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);

        // It follows the event, and says when it is called off.
        await g.Ok(g.Put("2030-01-13T10:00", "2030-01-13T12:00"));
        await g.Ok(g.Cancel(true));
        var sheet = (await (await Open(token)).Content.ReadFromJsonAsync<CallSheetResponse>(OrganizationHelpers.Json))!;
        Assert.Equal((new DateTime(2030, 1, 13, 10, 0, 0), true), (sheet.StartsAt, sheet.IsCancelled));
    }

    [Fact]
    public async Task Links_end_a_day_after_the_event_or_when_sharing_stops()
    {
        var g = await NewGroup();
        var (first, second) = (await g.Share(), await g.Share());
        Assert.Equal(2, (await g.Sheet()).Links!.Count);
        foreach (var wrong in new[] { "", "x", LinkToken.New() })
            Assert.NotEqual(HttpStatusCode.OK, (await Open(wrong)).StatusCode);

        var now = DateTime.UtcNow.AddHours(5.5); // India's clock.
        await g.Ok(g.Put($"{now.AddHours(-26):yyyy-MM-ddTHH:mm}", $"{now.AddHours(-23):yyyy-MM-ddTHH:mm}"));
        Assert.Equal(HttpStatusCode.OK, (await Open(first)).StatusCode);
        await g.Ok(g.Put($"{now.AddHours(-28):yyyy-MM-ddTHH:mm}", $"{now.AddHours(-25):yyyy-MM-ddTHH:mm}"));
        Assert.Equal(HttpStatusCode.NotFound, (await Open(first)).StatusCode);
        Assert.Empty((await g.Sheet()).Links!);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.PostAsync($"{g.EventUrl}/call-sheet/links", null)).StatusCode);

        await g.Ok(g.Put());
        Assert.Equal(HttpStatusCode.OK, (await Open(second)).StatusCode);
        await g.Ok(g.Admin.DeleteAsync($"{g.EventUrl}/call-sheet/links"));
        foreach (var token in new[] { first, second }) Assert.Equal(HttpStatusCode.NotFound, (await Open(token)).StatusCode);

        var third = await g.Share();
        await g.Ok(g.Admin.DeleteAsync(g.EventUrl));
        Assert.Equal(HttpStatusCode.NotFound, (await Open(third)).StatusCode);
    }

    [Fact]
    public async Task Links_are_limited_and_only_a_hash_is_stored()
    {
        var g = await NewGroup();
        var token = await g.Share();
        for (var i = 1; i < CallSheetEndpoints.MaxLinks; i++) await g.Share();
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.PostAsync($"{g.EventUrl}/call-sheet/links", null)).StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().CallSheetLinks
            .IgnoreQueryFilters([AppDbContext.TenantFilter]).Where(l => l.OrganizationId == g.Id).Select(l => l.TokenHash).ToListAsync();
        Assert.Contains(LinkToken.Hash(token), stored);
        Assert.DoesNotContain(token, stored);
    }

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Every_member_reads_the_sheet_but_only_managers_share_and_see_answers(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        await g.Ok(g.ReplyFor(g.Ravi, CallReply.Declined));
        var client = await factory.Join(g.Admin, g.Id, role, "Someone");
        var seen = await client.Read<EventCallSheetResponse>($"{g.EventUrl}/call-sheet");
        Assert.Equal((manages ? 0 : (int?)null, manages ? CallReply.Declined : null),
            (seen.Links?.Count, seen.Event.Called.Single(c => c.Name == "Ravi").Reply));
        Assert.Equal(manages ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await client.PostAsync($"{g.EventUrl}/call-sheet/links", null)).StatusCode);
        Assert.Equal(manages ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden, (await client.DeleteAsync($"{g.EventUrl}/call-sheet/links")).StatusCode);
        Assert.Equal(manages ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden, (await g.ReplyFor(g.Ravi, null, client)).StatusCode);
        // Not called, so there is nothing to answer.
        Assert.Equal(HttpStatusCode.NotFound, (await g.ReplyOwn(client, CallReply.Confirmed)).StatusCode);
    }

    [Fact]
    public async Task People_answer_for_themselves()
    {
        var g = await NewGroup();
        await g.Ok(g.ReplyOwn(g.Member, CallReply.Confirmed));
        Assert.Equal(CallReply.Confirmed, await g.ReplyOf("Asha"));
        var mine = Assert.Single((await g.Member.Read<MyScheduleResponse>($"/api/orgs/{g.Id}/my-schedule")).Events);
        Assert.Equal((true, CallReply.Confirmed), (mine.AcceptsReplies, mine.Called.Single(c => c.IsYou).Reply));
        await g.Ok(g.ReplyOwn(g.Member, CallReply.Declined));
        Assert.Equal(CallReply.Declined, await g.ReplyOf("Asha"));
        await g.Ok(g.ReplyOwn(g.Member, null));
        Assert.Null(await g.ReplyOf("Asha"));

        // They would agree to something they have not seen.
        Assert.Equal(HttpStatusCode.Conflict, (await g.ReplyOwn(g.Member, CallReply.Confirmed, "2030-01-12T17:00")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.ReplyOwn(g.Member, CallReply.Confirmed, endsAt: "2030-01-12T20:00")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.ReplyFor(g.Asha, CallReply.Confirmed, startsAt: "2030-01-12T17:00")).StatusCode);

        // Answers of a whole cast would fill the log. What a manager enters is there once.
        Task<string> Log() => g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity");
        Assert.DoesNotContain("CallAnswered", await Log());
        await g.Ok(g.ReplyFor(g.Asha, CallReply.Confirmed));
        await g.Ok(g.ReplyFor(g.Ravi, CallReply.Confirmed));
        Assert.Equal(2, (await Log()).Split("CallAnswered").Length);
    }

    [Fact]
    public async Task An_answer_ends_when_what_it_was_for_changes()
    {
        var g = await NewGroup();
        async Task Answer()
        {
            foreach (var call in (await g.Sheet()).Event.Called)
                await g.Ok(g.ReplyFor(call.ContactId!.Value, CallReply.Confirmed));
        }
        async Task<(CallReply?, CallReply?)> Answers() => (await g.ReplyOf("Asha"), await g.ReplyOf("Ravi"));
        var (both, none) = (((CallReply?)CallReply.Confirmed, (CallReply?)CallReply.Confirmed), ((CallReply?)null, (CallReply?)null));

        await Answer();
        await g.Ok(g.Put(title: "Act 2"));
        Assert.Equal(both, await Answers());
        await g.Ok(g.Put(title: "Act 2", callTimes: [new(g.Asha, 30)]));
        Assert.Equal((null, CallReply.Confirmed), await Answers());
        await Answer();
        await g.Ok(g.Put(Start, "2030-01-12T21:30"));
        Assert.Equal(none, await Answers());
        await Answer();
        await g.Ok(g.Put(Start, "2030-01-12T21:30", noVenue: true));
        Assert.Equal(none, await Answers());

        await Answer();
        await g.Ok(g.Cancel(true));
        Assert.Equal(HttpStatusCode.Conflict, (await g.ReplyFor(g.Asha, CallReply.Declined)).StatusCode);
        Assert.Equal(both, await Answers());
        await g.Ok(g.Cancel(false));
        Assert.Equal(none, await Answers());
    }

    [Fact]
    public async Task Answers_close_when_the_event_is_over_and_stay_as_a_record()
    {
        var g = await NewGroup();
        await g.Ok(g.Put("2026-01-12T18:00", "2026-01-12T21:00"));
        Assert.Equal(HttpStatusCode.Conflict, (await g.ReplyFor(g.Asha, CallReply.Confirmed)).StatusCode);
        Assert.False((await g.Sheet()).Event.AcceptsReplies);
    }

    [Fact]
    public async Task Merging_keeps_the_answer_to_the_time_that_stays()
    {
        var g = await NewGroup();
        var twin = await g.AddPerson("Ravi K", "Lights");
        await g.Ok(g.Put(calls: [g.Ravi, twin], callTimes: [new(g.Ravi, 60)]));
        await g.Ok(g.ReplyFor(g.Ravi, CallReply.Confirmed));
        await g.Ok(g.ReplyFor(twin, CallReply.Declined));
        await g.Ok(g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/contacts/{g.Ravi}/merge", new { duplicateId = twin }));
        var call = Assert.Single((await g.Sheet()).Event.Called);
        Assert.Equal(("Ravi", null, CallReply.Declined), (call.Name, call.CallOffset, call.Reply));
    }

    private Task<HttpResponseMessage> Open(string token) =>
        factory.CreateProxiedClient().PostAsJsonAsync("/api/call-sheet", new { token });

    private async Task<Group> NewGroup()
    {
        var admin = await factory.NewUser("Admin");
        var id = await admin.CreateOrganization();
        var member = await factory.Join(admin, id, OrganizationRole.Cast, "Asha");
        var production = (await (await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
            new { title = "Hamlet", description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null }))
            .Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        var group = new Group(admin, member, id, production);
        await group.SetUp();
        return group;
    }

    private class Group(HttpClient admin, HttpClient member, Guid id, Guid production)
    {
        private Guid venue, scheduled;

        public HttpClient Admin => admin;
        public HttpClient Member => member;
        public Guid Id => id;
        public Guid Asha { get; private set; }
        public Guid Ravi { get; private set; }
        public string ProductionUrl => $"/api/orgs/{id}/productions/{production}";
        public string EventUrl => $"/api/orgs/{id}/events/{scheduled}";

        public async Task SetUp()
        {
            Asha = (await admin.Contacts(id)).Single(c => c.Name == "Asha").Id;
            await AddToTeam(Asha, "Cast");
            Ravi = await AddPerson("Ravi", "Lights");
            await Ok(admin.PostAsJsonAsync($"/api/orgs/{id}/venues", new { name = "Main Hall", address = "12 Mall Road", note = "Private to members" }),
                HttpStatusCode.Created, HttpStatusCode.NoContent);
            venue = (await admin.Read<List<VenueResponse>>($"/api/orgs/{id}/venues")).Single().Id;
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/events", Body(Start, End, [Asha, Ravi], null, null, null, false));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            scheduled = (await response.Content.ReadFromJsonAsync<EventResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task<Guid> AddPerson(string name, string department)
        {
            var contact = await admin.CreateContact(id, name);
            await AddToTeam(contact, department);
            return contact;
        }

        private Task AddToTeam(Guid contactId, string department) =>
            Ok(admin.PostAsJsonAsync($"{ProductionUrl}/team", new { contactId, department, jobTitle = (string?)null }));

        public async Task<Guid> Publish(string text)
        {
            var response = await admin.PostAsJsonAsync($"{ProductionUrl}/script/versions", new ImportScriptRequest("play.txt", text, [], []));
            var version = (await response.Content.ReadFromJsonAsync<CreatedScriptResponse>(OrganizationHelpers.Json))!.VersionId;
            await Ok(admin.PostAsync($"{ProductionUrl}/script/versions/{version}/publish", null));
            return version;
        }

        public Task Cast(string character, Guid person, CastingPart part) =>
            Ok(admin.PutAsJsonAsync($"{ProductionUrl}/casting", new CastCharacterRequest(character, [new(person, part)]), OrganizationHelpers.Json));

        private object Body(
            string startsAt, string endsAt, Guid[]? contactIds, IReadOnlyList<CallTimeRequest>? callTimes,
            IReadOnlyList<EventSceneRequest>? scenes, string? title, bool noVenue) => new
            {
                productionId = production,
                type = "Rehearsal",
                title,
                startsAt = $"{startsAt}:00",
                endsAt = $"{endsAt}:00",
                venueId = noVenue ? (Guid?)null : venue,
                note = "Bring water",
                contactIds,
                callTimes,
                scenes,
            };

        public Task<HttpResponseMessage> Put(
            string startsAt = Start, string endsAt = End, Guid[]? calls = null, IReadOnlyList<CallTimeRequest>? callTimes = null,
            IReadOnlyList<EventSceneRequest>? scenes = null, string? title = null, bool noVenue = false) =>
            admin.PutAsJsonAsync(EventUrl, Body(startsAt, endsAt, calls, callTimes, scenes, title, noVenue));

        public Task<HttpResponseMessage> Cancel(bool isCancelled) => admin.PutAsJsonAsync($"{EventUrl}/cancellation", new { isCancelled });

        public Task<EventCallSheetResponse> Sheet() => admin.Read<EventCallSheetResponse>($"{EventUrl}/call-sheet");

        public async Task<CallReply?> ReplyOf(string name) => (await Sheet()).Event.Called.Single(c => c.Name == name).Reply;

        public async Task<string> Share()
        {
            var response = await admin.PostAsync($"{EventUrl}/call-sheet/links", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<CreatedCallSheetLinkResponse>(OrganizationHelpers.Json))!.Token;
        }

        /// <summary>From a page that shows the event as it is now, unless it is given another time.</summary>
        public async Task<HttpResponseMessage> ReplyFor(Guid contact, CallReply? reply, HttpClient? client = null, string? startsAt = null)
        {
            var now = (await Sheet()).Event;
            var starts = startsAt is null ? now.Called.Single(c => c.ContactId == contact).StartsAt : DateTime.Parse(startsAt);
            return await (client ?? admin).PutAsJsonAsync($"{EventUrl}/calls/{contact}/reply",
                new CallReplyRequest(reply, starts, now.EndsAt, now.VenueId), OrganizationHelpers.Json);
        }

        public Task<HttpResponseMessage> ReplyOwn(HttpClient client, CallReply? reply, string startsAt = Start, string endsAt = End) =>
            client.PutAsJsonAsync($"{EventUrl}/my-reply", new { reply = reply?.ToString(), startsAt = $"{startsAt}:00", endsAt = $"{endsAt}:00", venueId = venue });

        public async Task Ok(Task<HttpResponseMessage> answer, params HttpStatusCode[] expected) =>
            Assert.Contains((await answer).StatusCode, expected.DefaultIfEmpty(HttpStatusCode.NoContent));
    }
}
