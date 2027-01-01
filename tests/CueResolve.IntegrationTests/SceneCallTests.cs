using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Productions;
using CueResolve.Api.Scheduling;
using CueResolve.Api.Scripts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scripts;

namespace CueResolve.IntegrationTests;

/// <summary>Events that are about scenes of the script, and people who are called at their own times.</summary>
public class SceneCallTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Play = "Scene 1\n\nRam: Who is there?\n\nScene 2\n\nSita: Me.\n\nदृश्य 3\n\nराजा: कौन है?";

    [Fact]
    public async Task Scenes_and_call_times_are_kept_and_changed()
    {
        var g = await NewGroup();
        var (ravi, asha) = (await g.AddPerson("Ravi"), await g.AddPerson("Asha"));
        var lines = await g.Headings();
        var id = await g.Create([ravi, asha], [new(asha, 60)], [new(null, lines[0], null), new(null, lines[1], 60)]);

        var found = await g.Event();
        Assert.Equal([("Scene 1", null), ("Scene 2", 60)], found.Scenes.Select(s => (s.Title, s.StartOffset)));
        Assert.Equal(new DateTime(2030, 1, 12, 19, 0, 0), found.Scenes[1].StartsAt);
        Assert.Equal([(new DateTime(2030, 1, 12, 19, 0, 0), 60), (new DateTime(2030, 1, 12, 18, 0, 0), (int?)null)],
            found.Called.Select(c => (c.StartsAt, c.CallOffset)));

        // A page from before they existed. Times move with the event.
        await g.Ok(g.Put(id, null, null, null, "2030-01-13T10:00", "2030-01-13T13:00"));
        found = await g.Event();
        Assert.Equal(new DateTime(2030, 1, 13, 11, 0, 0), found.Scenes[1].StartsAt);
        Assert.Equal(new DateTime(2030, 1, 13, 11, 0, 0), found.Called[0].StartsAt);

        // One scene goes, one comes, and one keeps its place with another time.
        await g.Ok(g.Put(id, null, [new(ravi, -30), new(asha, 0)], [new(found.Scenes[1].Id, null, 30), new(null, lines[2], null)]));
        found = await g.Event();
        Assert.Equal([("दृश्य 3", null), ("Scene 2", 30)], found.Scenes.Select(s => (s.Title, s.StartOffset)));
        Assert.Equal([null, -30], found.Called.Select(c => c.CallOffset));
        await g.Ok(g.Put(id, null, null, []));
        Assert.Empty((await g.Event()).Scenes);
    }

    [Fact]
    public async Task Impossible_scenes_and_times_are_refused()
    {
        var g = await NewGroup();
        var other = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var line = (await g.Headings())[0];
        var id = await g.Create([ravi], [new(ravi, 120)], [new(null, line, 120)]);

        foreach (var scene in new EventSceneRequest[]
        {
            new(null, line, -1), new(null, line, 180), new(null, (await other.Headings())[0], null), new(null, Guid.NewGuid(), null),
            new(null, null, null), new(Guid.NewGuid(), null, null),
        }) Assert.Equal(HttpStatusCode.Conflict, await g.Put(id, null, null, [scene]));
        Assert.Equal(HttpStatusCode.Conflict, await g.Put(id, null, null, [new(null, line, null), new(null, line, 5)]));
        foreach (var offset in new[] { -241, 180 })
            Assert.Equal(HttpStatusCode.Conflict, await g.Put(id, null, [new(ravi, offset)], null));
        // Too short now for the scene and the call.
        Assert.Equal(HttpStatusCode.Conflict, await g.Put(id, null, null, null, endsAt: "2030-01-12T20:00"));
        Assert.Equal(HttpStatusCode.Conflict, await g.Put(id, null, null, [], endsAt: "2030-01-12T20:00"));
        await g.Ok(g.Put(id, null, [new(ravi, null)], [], endsAt: "2030-01-12T20:00"));
    }

    [Fact]
    public async Task Another_production_has_other_scenes()
    {
        var g = await NewGroup();
        var id = await g.Create([], [], [new(null, (await g.Headings())[0], null)]);
        g.Production = await g.CreateProduction("Macbeth");
        await g.Ok(g.Put(id, null, null, null));
        Assert.Empty((await g.Event()).Scenes);
    }

    [Fact]
    public async Task Conflicts_count_from_the_own_call_time()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        await g.Ok(g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/contacts/{ravi}/unavailability", new
        {
            firstDay = "2030-01-12",
            lastDay = "2030-01-12",
            startTime = "17:00:00",
            endTime = "19:00:00",
            weekdays = Array.Empty<string>(),
            reason = (string?)null,
        }), HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Post([ravi], [], [])).StatusCode);
        var id = await g.Create([ravi], [new(ravi, 60)], []);
        Assert.Empty((await g.Event()).Conflicts!);
        Assert.Equal(HttpStatusCode.Conflict, await g.Put(id, null, [new(ravi, 30)], null));
        Assert.Equal(HttpStatusCode.Conflict, await g.Put(id, null, [new(ravi, null)], null));

        // Called to another event that only starts later, but calls them early.
        var later = new[] { "2030-01-12T22:00", "2030-01-12T23:00" };
        Assert.Equal(HttpStatusCode.Created, (await g.Post([ravi], [], [], later[0], later[1])).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Post([ravi], [new(ravi, -90)], [], "2030-01-12T22:00", "2030-01-12T23:30")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await g.Put(id, [], null, null));
        Assert.Equal(HttpStatusCode.Created, (await g.Post([ravi], [new(ravi, -90)], [], "2030-01-12T23:00", "2030-01-12T23:30", "Quick change")).StatusCode);
    }

    [Fact]
    public async Task New_dates_away_only_affect_the_hours_someone_is_called()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        await g.Create([ravi], [new(ravi, 60)], []);
        async Task<int> Affected(string from, string to)
        {
            var response = await g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/contacts/{ravi}/unavailability", new
            {
                firstDay = "2030-01-12",
                lastDay = "2030-01-12",
                startTime = from,
                endTime = to,
                weekdays = Array.Empty<string>(),
                reason = (string?)null,
            });
            return (await response.Content.ReadFromJsonAsync<UnavailabilityAddedResponse>(OrganizationHelpers.Json))!.AffectedEvents.Count;
        }
        Assert.Equal(0, await Affected("17:00:00", "19:00:00"));
        Assert.Equal(1, await Affected("17:00:00", "19:01:00"));
    }

    [Fact]
    public async Task Scenes_follow_a_new_version_and_come_back_with_an_old_one()
    {
        var g = await NewGroup();
        var old = await g.Headings();
        await g.Create([], [], [new(null, old[0], null), new(null, old[1], 30), new(null, old[2], 60)]);
        var past = await g.Create([], [], [new(null, old[1], null)], "2026-01-12T18:00", "2026-01-12T21:00");

        // A scene in front renumbers the others, and the last one is gone.
        await g.Publish("Scene 1\n\nVidushak: A new beginning.\n\nScene 2\n\nRam: Who is there?\n\nScene 3\n\nSita: Me.");
        var current = await g.Headings();
        var scenes = (await g.Event()).Scenes;
        Assert.Equal([("Scene 2", current[1]), ("Scene 3", current[2]), ("दृश्य 3", (Guid?)null)], scenes.Select(s => (s.Title, s.LineId)));
        var before = Assert.Single(await g.Events("2026-01-01", "2026-02-01"));
        Assert.Equal((past, "Scene 2"), (before.Id, Assert.Single(before.Scenes).Title));
        // The lost one can stay while others change.
        await g.Ok(g.Put(before.Id == past ? (await g.Event()).Id : default, null, null,
            scenes.Select(s => new EventSceneRequest(s.Id, s.LineId, s.StartOffset + 1)).ToList()));
        Assert.Equal(3, (await g.Event()).Scenes.Count);

        await g.Ok(g.Admin.PostAsync($"{g.ProductionUrl}/script/versions/{g.Versions[0]}/restore", null));
        Assert.Equal([("Scene 1", old[0]), ("Scene 2", old[1]), ("दृश्य 3", old[2])], (await g.Event()).Scenes.Select(s => (s.Title, s.LineId!.Value)));
    }

    [Fact]
    public async Task A_cut_scene_is_not_mistaken_for_the_one_that_gets_its_number()
    {
        var g = await NewGroup("Scene 1\n\nRam: Who is there?\n\nScene 2\n\nSita: Me.\n\nScene 3\n\nRaja: Silence in the hall!");
        await g.Create([], [], [new(null, (await g.Headings())[1], null)]);
        await g.Publish("Scene 1\n\nRam: Who is there?\n\nScene 2\n\nRaja: Silence in the hall!");
        Assert.Null(Assert.Single((await g.Event()).Scenes).LineId);
    }

    [Fact]
    public async Task An_event_that_is_moved_ahead_catches_up_with_the_script()
    {
        var g = await NewGroup();
        var id = await g.Create([], [], [new(null, (await g.Headings())[1], 30)], "2026-01-12T18:00", "2026-01-12T21:00");
        await g.Publish("Scene 1\n\nVidushak: New.\n\nScene 2\n\nRam: Who is there?\n\nScene 3\n\nSita: Me.");
        await g.Ok(g.Put(id, null, null, null));
        var scene = Assert.Single((await g.Event()).Scenes);
        Assert.Equal(("Scene 3", (await g.Headings())[2], 30), (scene.Title, scene.LineId!.Value, scene.StartOffset));
    }

    [Fact]
    public async Task Corrected_and_joined_headings_show_on_the_event()
    {
        var g = await NewGroup("Scene 1\n\nRam: Hello.\n\nScene 2\nScene 2 in the garden\n\nSita: Me.");
        var headings = (await g.Admin.Read<ScriptResponse>($"{g.ProductionUrl}/script")).Lines.Where(l => l.Kind == ScriptLineKind.Scene).ToList();
        var garden = (await g.Headings())[^1];
        await g.Create([], [], [new(null, garden, null)]);
        var lines = $"{g.ProductionUrl}/script/versions/{g.Versions[0]}/lines";
        await g.Ok(g.Admin.PostAsync($"{lines}/{headings[1].Id}/join", null), HttpStatusCode.OK);
        var scene = Assert.Single((await g.Event()).Scenes);
        Assert.Equal((headings[1].Id, "Scene 2 Scene 2 in the garden"), (scene.LineId!.Value, scene.Title));

        await g.Ok(g.Admin.PutAsJsonAsync($"{lines}/{headings[1].Id}", new ScriptLineChangeRequest(
            new(ScriptLineKind.Scene, scene.Title, null), new(ScriptLineKind.Scene, "The garden", null)), OrganizationHelpers.Json), HttpStatusCode.OK);
        Assert.Equal("The garden", Assert.Single((await g.Event()).Scenes).Title);
    }

    [Fact]
    public async Task Merging_keeps_the_earlier_call_time()
    {
        var g = await NewGroup();
        var (asha, twin) = (await g.AddPerson("Asha"), await g.AddPerson("Asha K"));
        await g.Create([asha, twin], [new(asha, 90)], []);
        await g.Ok(g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/contacts/{asha}/merge", new { duplicateId = twin }));
        Assert.Null(Assert.Single((await g.Event()).Called).CallOffset);
    }

    [Fact]
    public async Task Another_production_starts_without_the_old_call_times()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var id = await g.Create([ravi], [new(ravi, 60)], []);
        g.Production = await g.CreateProduction("Macbeth");
        await g.AddToTeam(ravi);
        await g.Ok(g.Put(id, [ravi], [], null));
        Assert.Null(Assert.Single((await g.Event()).Called).CallOffset);
    }

    [Fact]
    public async Task An_accepted_conflict_stays_accepted_when_the_other_call_time_changes()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        var first = await g.Create([ravi], [], []);
        Assert.Equal(HttpStatusCode.Created, (await g.Post([ravi], [], [], "2030-01-12T20:00", "2030-01-12T22:00", "He comes late")).StatusCode);
        await g.Ok(g.Put(first, null, [new(ravi, 60)], null));
        var second = (await g.Events()).Single(e => e.Id != first);
        Assert.Equal(("He comes late", true), (second.OverrideReason, Assert.Single(second.Conflicts!).IsOverridden));
    }

    [Fact]
    public async Task Deleting_a_heading_keeps_the_scene_on_the_event()
    {
        var g = await NewGroup();
        var line = (await g.Headings())[1];
        await g.Create([], [], [new(null, line, null)]);
        await g.Ok(g.Admin.DeleteAsync($"{g.ProductionUrl}/script/versions/{g.Versions[0]}/lines/{line}"), HttpStatusCode.OK, HttpStatusCode.NoContent);
        var scene = Assert.Single((await g.Event()).Scenes);
        Assert.Equal(("Scene 2", null), (scene.Title, scene.LineId));
    }

    [Fact]
    public async Task Members_see_their_own_time_also_in_the_phone_calendar()
    {
        var g = await NewGroup();
        var member = await factory.Join(g.Admin, g.Id, OrganizationRole.Cast, "Asha");
        var asha = (await g.Admin.Contacts(g.Id)).Single(c => c.Name == "Asha").Id;
        await g.AddToTeam(asha);
        var ravi = await g.AddPerson("Ravi");
        var id = await g.Create([asha, ravi], [new(asha, 90)], [new(null, (await g.Headings())[0], null)]);

        var mine = Assert.Single((await member.Read<MyScheduleResponse>($"/api/orgs/{g.Id}/my-schedule")).Events);
        Assert.Equal(new DateTime(2030, 1, 12, 19, 30, 0), mine.Called.Single(c => c.IsYou).StartsAt);
        Assert.All(mine.Called, c => Assert.Null(c.ContactId));
        Assert.Equal("Scene 1", Assert.Single(mine.Scenes).Title);
        Assert.Equal(HttpStatusCode.Forbidden, await g.Put(id, null, null, [], client: member));

        var link = await member.PostAsync($"/api/orgs/{g.Id}/calendar-feed", null);
        var token = (await link.Content.ReadFromJsonAsync<CreatedCalendarFeedResponse>(OrganizationHelpers.Json))!.Token;
        Assert.Contains("DTSTART:20300112T140000Z", await factory.CreateProxiedClient().GetStringAsync($"/api/calendar.ics?key={token}"));
    }

    private async Task<Group> NewGroup(string play = Play)
    {
        var admin = await factory.NewUser("Admin");
        var group = new Group(admin, await admin.CreateOrganization());
        group.Production = await group.CreateProduction("Hamlet");
        await group.Publish(play);
        return group;
    }

    private class Group(HttpClient admin, Guid id)
    {
        public HttpClient Admin => admin;
        public Guid Id => id;
        public Guid Production { get; set; }
        public List<Guid> Versions { get; } = [];
        public string ProductionUrl => $"/api/orgs/{id}/productions/{Production}";

        public async Task<Guid> CreateProduction(string title)
        {
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
                new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task Publish(string text)
        {
            var response = await admin.PostAsJsonAsync($"{ProductionUrl}/script/versions", new ImportScriptRequest("play.txt", text, [], []));
            Versions.Add((await response.Content.ReadFromJsonAsync<CreatedScriptResponse>(OrganizationHelpers.Json))!.VersionId);
            await Ok(admin.PostAsync($"{ProductionUrl}/script/versions/{Versions[^1]}/publish", null));
        }

        public async Task<List<Guid>> Headings() =>
            (await admin.Read<CastingResponse>($"{ProductionUrl}/casting")).Scenes.Select(s => s.Id!.Value).ToList();

        public async Task<Guid> AddPerson(string name)
        {
            var contact = await admin.CreateContact(id, name);
            await AddToTeam(contact);
            return contact;
        }

        public Task AddToTeam(Guid contactId) =>
            Ok(admin.PostAsJsonAsync($"{ProductionUrl}/team", new { contactId, department = "Cast", jobTitle = (string?)null }));

        private object Body(
            string startsAt, string endsAt, Guid[]? contactIds, IReadOnlyList<CallTimeRequest>? callTimes, IReadOnlyList<EventSceneRequest>? scenes,
            string? overrideReason = null) => new
            {
                productionId = Production,
                type = "Rehearsal",
                title = (string?)null,
                venueId = (Guid?)null,
                note = (string?)null,
                startsAt = $"{startsAt}:00",
                endsAt = $"{endsAt}:00",
                contactIds,
                callTimes,
                scenes,
                overrideReason,
            };

        public Task<HttpResponseMessage> Post(
            Guid[] calls, IReadOnlyList<CallTimeRequest> times, IReadOnlyList<EventSceneRequest> scenes,
            string startsAt = "2030-01-12T18:00", string endsAt = "2030-01-12T21:00", string? overrideReason = null) =>
            admin.PostAsJsonAsync($"/api/orgs/{id}/events", Body(startsAt, endsAt, calls, times, scenes, overrideReason));

        public async Task<Guid> Create(
            Guid[] calls, IReadOnlyList<CallTimeRequest> times, IReadOnlyList<EventSceneRequest> scenes,
            string startsAt = "2030-01-12T18:00", string endsAt = "2030-01-12T21:00")
        {
            var response = await Post(calls, times, scenes, startsAt, endsAt);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<EventResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task<HttpStatusCode> Put(
            Guid scheduled, Guid[]? calls, IReadOnlyList<CallTimeRequest>? times, IReadOnlyList<EventSceneRequest>? scenes,
            string startsAt = "2030-01-12T18:00", string endsAt = "2030-01-12T21:00", HttpClient? client = null) =>
            (await (client ?? admin).PutAsJsonAsync($"/api/orgs/{id}/events/{scheduled}", Body(startsAt, endsAt, calls, times, scenes))).StatusCode;

        public async Task Ok(Task<HttpStatusCode> answer) => Assert.Equal(HttpStatusCode.NoContent, await answer);

        public async Task Ok(Task<HttpResponseMessage> answer, params HttpStatusCode[] expected) =>
            Assert.Contains((await answer).StatusCode, expected.DefaultIfEmpty(HttpStatusCode.NoContent));

        public Task<List<EventResponse>> Events(string from = "2030-01-01", string to = "2030-02-01") =>
            admin.Read<List<EventResponse>>($"/api/orgs/{id}/events?from={from}&to={to}");

        public async Task<EventResponse> Event() => Assert.Single(await Events());
    }
}
