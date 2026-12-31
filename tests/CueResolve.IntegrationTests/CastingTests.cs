using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Productions;
using CueResolve.Api.Scripts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scripts;
using static CueResolve.Domain.Scripts.CastingPart;

namespace CueResolve.IntegrationTests;

/// <summary>Who plays whom, who is in which scene, and what happens to that when people, names and scripts change.</summary>
public class CastingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Play = "Scene 1\n\nRam: Where?\nSita: Here.\nRam: Oh.\n\nScene 2\n\nSita: Alone.";

    [Fact]
    public async Task Characters_come_from_the_script_and_are_cast()
    {
        var g = await NewGroup();
        var (ravi, asha) = (await g.AddPerson("Ravi"), await g.AddPerson("Asha"));
        var casting = await g.Casting();
        Assert.True(casting.HasScript);
        Assert.Equal([(null, "Ram", 2), (null, "Sita", 2)], casting.Characters.Select(c => (c.Id, c.Name, c.Lines)));
        Assert.Equal([("Scene 1", "Ram,Sita"), ("Scene 2", "Sita")], casting.Scenes.Select(s => (s.Title!, string.Join(',', s.Speaking))));

        Assert.Equal(HttpStatusCode.NoContent, await g.Cast("ram", (asha, Understudy), (ravi, Main)));
        Assert.Equal([("Ravi", Main, ravi), ("Asha", Understudy, asha)], (await g.People("Ram")).Select(p => (p.Name, p.Part, p.ContactId!.Value)));
        // The same again changes nothing.
        Assert.Equal(HttpStatusCode.NoContent, await g.Cast("Ram", (ravi, Main)));
        // Only what is sent changes.
        Assert.Equal(HttpStatusCode.NoContent, await g.Cast("Ram", (asha, Main)));
        Assert.Equal(HttpStatusCode.NoContent, await g.Cast("Ram", (ravi, null)));
        Assert.Equal(("Asha", Main), Assert.Single((await g.People("Ram")).Select(p => (p.Name, p.Part))));

        var outsider = await g.Admin.CreateContact(g.Id, "Outsider");
        Assert.Equal(HttpStatusCode.Conflict, await g.Cast("Ram", (outsider, Main)));
        Assert.Equal(HttpStatusCode.NotFound, await g.Cast("Ram", (Guid.NewGuid(), Main)));
        Assert.Equal(HttpStatusCode.NotFound, await g.Cast("Nobody", (ravi, Main)));

        var log = await g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity");
        Assert.Equal(4, log.Split("\"PersonCast\"").Length - 1 + log.Split("\"PersonUncast\"").Length - 1);
        Assert.DoesNotContain("Sita", log);
    }

    [Fact]
    public async Task Silent_characters_are_added_and_one_person_in_two_parts_is_pointed_out()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        Assert.Equal(HttpStatusCode.NoContent, await g.Add(" Guard "));
        Assert.Equal(HttpStatusCode.Conflict, await g.Add("GUARD"));
        Assert.Equal(HttpStatusCode.Conflict, await g.Add("sita"));
        Assert.Equal(HttpStatusCode.BadRequest, await g.Add(" . "));
        await g.Cast("Guard", (ravi, Main));
        await g.Cast("Ram", (ravi, Main));
        var scenes = (await g.Casting()).Scenes;
        Assert.All(scenes, s => Assert.Empty(s.Clashes));

        Assert.Equal(HttpStatusCode.NoContent, await g.Silent(scenes[0].Id!.Value, ["guard", "Guard"]));
        Assert.Equal(HttpStatusCode.NoContent, await g.Silent(scenes[1].Id!.Value, ["Ram"]));
        scenes = (await g.Casting()).Scenes;
        Assert.Equal(["Guard"], scenes[0].Silent);
        Assert.Equal(["Ram"], scenes[1].Silent);
        var clash = Assert.Single(scenes[0].Clashes);
        Assert.Equal(("Ravi", "Ram,Guard"), (clash.Person, string.Join(',', clash.Characters)));
        Assert.Empty(scenes[1].Clashes);

        // An understudy is not on stage until they step in.
        await g.Cast("Guard", (ravi, Understudy));
        Assert.Empty((await g.Casting()).Scenes[0].Clashes);
        await g.Silent(scenes[0].Id!.Value, [], ["Guard"]);
        Assert.Empty((await g.Casting()).Scenes[0].Silent);
        Assert.Equal(HttpStatusCode.NotFound, await g.Silent(scenes[0].Id!.Value, ["Nobody"]));
        Assert.Equal(HttpStatusCode.NotFound, await g.Silent(Guid.NewGuid(), ["Ram"]));
    }

    [Fact]
    public async Task Characters_can_be_cast_before_there_is_a_script()
    {
        var g = await NewGroup(script: null);
        var ravi = await g.AddPerson("Ravi");
        await g.Add("ram");
        await g.Cast("ram", (ravi, Main));
        var casting = await g.Casting();
        Assert.False(casting.HasScript);
        Assert.Empty(casting.Scenes);
        await g.Publish(Play);
        Assert.Equal("Ravi", Assert.Single(await g.People("Ram")).Name);
        Assert.Equal(["Ram", "Sita"], (await g.Casting()).Characters.Select(c => c.Name));
    }

    [Fact]
    public async Task Casting_outlives_a_new_version_and_follows_new_names()
    {
        var g = await NewGroup();
        var (ravi, asha) = (await g.AddPerson("Ravi"), await g.AddPerson("Asha"));
        await g.Cast("Ram", (ravi, Main));
        await g.Cast("Sita", (ravi, Understudy), (asha, Main));
        await g.Silent((await g.Casting()).Scenes[1].Id!.Value, ["Ram"]);

        // Renamed in the published script.
        Assert.Equal(HttpStatusCode.NoContent, await g.RenameSpeaker("Ram", "Raghav"));
        Assert.Equal("Ravi", Assert.Single(await g.People("Raghav")).Name);
        Assert.Equal(["Raghav"], (await g.Casting()).Scenes[1].Silent);

        // Under another name in a new version: kept, and moved by hand.
        await g.Publish("Scene 0\n\nSita: New.\n\nSCENE 2\n\nSita: Alone.\n\nScene 3\n\nRaja: Yes.");
        var casting = await g.Casting();
        Assert.Equal(["", "Raghav", ""], casting.Scenes.Select(s => string.Join(',', s.Silent)));
        var raghav = casting.Characters.Single(c => c.Name == "Raghav");
        Assert.Equal((0, "Ravi"), (raghav.Lines, Assert.Single(raghav.People).Name));
        Assert.Equal(HttpStatusCode.Conflict, await g.Rename(raghav.Id!.Value, "Sita"));
        Assert.Equal(HttpStatusCode.NoContent, await g.Rename(raghav.Id!.Value, "raja"));
        Assert.Equal("Ravi", Assert.Single(await g.People("Raja")).Name);
        Assert.Equal(["Raja"], (await g.Casting()).Scenes[1].Silent);

        // Now it speaks, so only the script can rename or remove it.
        Assert.Equal(HttpStatusCode.Conflict, await g.Rename(raghav.Id!.Value, "Other"));
        Assert.Equal(HttpStatusCode.Conflict, await g.Delete(raghav.Id!.Value));

        // Two speakers become one: nobody is lost, nobody is there twice, and the bigger part stays.
        Assert.Equal(HttpStatusCode.NoContent, await g.RenameSpeaker("Raja", "Sita"));
        Assert.Equal([("Asha", Main), ("Ravi", Main)], (await g.People("Sita")).Select(p => (p.Name, p.Part)));
        Assert.Single((await g.Casting()).Characters);
    }

    [Fact]
    public async Task Correcting_the_script_does_not_lose_the_cast()
    {
        var g = await NewGroup("Scene 1\n\nScene 2\n\nRam: One.\nRam: Two.");
        await g.Cast("Ram", (await g.AddPerson("Ravi"), Main));
        await g.Add("Guard");
        await g.Add("Horse");
        var script = await g.Script();
        await g.Silent(script.Lines[0].Id, ["Horse"]);
        await g.Silent(script.Lines[1].Id, ["Guard", "Horse"]);

        // Two headings become one, with everyone from both.
        Assert.Equal(HttpStatusCode.OK, (await g.Admin.PostAsync($"{g.VersionUrl(script)}/lines/{script.Lines[0].Id}/join", null)).StatusCode);
        Assert.Equal(["Guard", "Horse"], Assert.Single((await g.Casting()).Scenes).Silent);

        // One line spelled another way and then given to someone else: Ram still speaks, and keeps his actor.
        var line = script.Lines[3];
        var change = new ScriptLineChangeRequest(new(line.Kind, line.Text, "Ram"), new(line.Kind, line.Text, "RAM"));
        Assert.Equal(HttpStatusCode.OK,
            (await g.Admin.PutAsJsonAsync($"{g.VersionUrl(script)}/lines/{line.Id}", change, OrganizationHelpers.Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await g.RenameSpeaker("RAM", "Mohan"));
        Assert.Equal("Ravi", Assert.Single(await g.People("Ram")).Name);
        Assert.Empty(await g.People("Mohan"));
    }

    [Fact]
    public async Task A_character_who_does_not_speak_can_be_deleted()
    {
        var g = await NewGroup();
        await g.Add("Guard");
        await g.Cast("Guard", (await g.AddPerson("Ravi"), Main));
        await g.Silent((await g.Casting()).Scenes[0].Id!.Value, ["Guard"]);
        var guard = (await g.Casting()).Characters.Single(c => c.Name == "Guard").Id!.Value;
        Assert.Equal(HttpStatusCode.NoContent, await g.Delete(guard));
        Assert.Equal(HttpStatusCode.NotFound, await g.Delete(guard));
        Assert.Empty((await g.Casting()).Scenes[0].Silent);

        // Everything goes with the production.
        await g.Add("Guard");
        await g.Silent((await g.Casting()).Scenes[0].Id!.Value, ["Guard"]);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{g.Production}")).StatusCode);
    }

    [Fact]
    public async Task Casting_ends_with_the_last_place_in_the_team_and_follows_a_merge()
    {
        var g = await NewGroup();
        var other = await g.CreateProduction("Macbeth");
        var (ravi, duplicate) = (await g.AddPerson("Ravi", "Cast", "Props"), await g.AddPerson("Ravi K"));
        await g.Cast("Ram", (ravi, Understudy), (duplicate, Main));
        await g.Cast("Sita", (duplicate, Understudy));
        Assert.Equal(HttpStatusCode.NoContent, await g.Admin.Merge(g.Id, ravi, duplicate));
        Assert.Equal((ravi, Main), Assert.Single((await g.People("Ram")).Select(p => (p.ContactId!.Value, p.Part))));
        Assert.Equal((ravi, Understudy), Assert.Single((await g.People("Sita")).Select(p => (p.ContactId!.Value, p.Part))));

        await g.LeaveTeam("Cast");
        Assert.Single(await g.People("Ram")); // Still in Props.
        await g.LeaveTeam("Props");
        Assert.Empty(await g.People("Ram"));
        Assert.Empty(await g.People("Sita"));
        // A character is only reached through its own production.
        await g.Add("Guard");
        var guard = (await g.Casting()).Characters.Single(c => c.Name == "Guard").Id;
        Assert.Equal(HttpStatusCode.NotFound,
            (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{other}/casting/characters/{guard}")).StatusCode);
    }

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Every_member_sees_the_cast_and_only_some_change_it(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        var client = await factory.Join(g.Admin, g.Id, role, "Meera");
        var meera = (await g.Admin.Contacts(g.Id)).Single(c => c.Name == "Meera").Id;
        await g.AddToTeam(meera, "Cast");
        await g.Add("Guard");
        await g.Cast("Ram", (meera, Main));

        var casting = await client.Read<CastingResponse>(g.Url);
        var person = Assert.Single(casting.Characters.Single(c => c.Name == "Ram").People);
        Assert.Equal(("Meera", true, manages ? meera : null), (person.Name, person.IsYou, person.ContactId));

        var expected = manages ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden;
        var guard = casting.Characters.Single(c => c.Name == "Guard").Id!.Value;
        Assert.Equal(expected, await g.Cast(client, "Sita", (meera, Understudy)));
        Assert.Equal(expected, await g.Add("Horse", client));
        Assert.Equal(expected, await g.Silent(casting.Scenes[0].Id!.Value, ["Guard"], client: client));
        Assert.Equal(expected, await g.Rename(guard, "Soldier", client));
        Assert.Equal(expected, await g.Delete(guard, client));
    }

    private async Task<Group> NewGroup(string? script = Play)
    {
        var admin = await factory.NewUser("Admin");
        var group = new Group(admin, await admin.CreateOrganization());
        group.Production = await group.CreateProduction("Hamlet");
        if (script is not null) await group.Publish(script);
        return group;
    }

    private class Group(HttpClient admin, Guid id)
    {
        public HttpClient Admin => admin;
        public Guid Id => id;
        public Guid Production { get; set; }
        private string ProductionUrl => $"/api/orgs/{id}/productions/{Production}";
        public string Url => $"{ProductionUrl}/casting";

        public async Task<Guid> CreateProduction(string title)
        {
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
                new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task Publish(string text)
        {
            var response = await admin.PostAsJsonAsync($"{ProductionUrl}/script/versions", new ImportScriptRequest("play.txt", text, [], []));
            var version = (await response.Content.ReadFromJsonAsync<CreatedScriptResponse>(OrganizationHelpers.Json))!.VersionId;
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"{ProductionUrl}/script/versions/{version}/publish", null)).StatusCode);
        }

        public Task<ScriptResponse> Script() => admin.Read<ScriptResponse>($"{ProductionUrl}/script");

        public string VersionUrl(ScriptResponse script) => $"{ProductionUrl}/script/versions/{script.Version!.Id}";

        public async Task<HttpStatusCode> RenameSpeaker(string from, string to)
        {
            var version = (await admin.Read<ScriptResponse>($"{ProductionUrl}/script")).Version!.Id;
            return (await admin.PutAsJsonAsync($"{ProductionUrl}/script/versions/{version}/speakers", new { from, to })).StatusCode;
        }

        public async Task<Guid> AddPerson(string name, params string[] departments)
        {
            var contact = await admin.CreateContact(id, name);
            foreach (var department in departments.DefaultIfEmpty("Cast")) await AddToTeam(contact, department);
            return contact;
        }

        public async Task AddToTeam(Guid contactId, string department) =>
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"{ProductionUrl}/team",
                new { contactId, department, jobTitle = (string?)null })).StatusCode);

        public async Task LeaveTeam(string department)
        {
            var entries = (await admin.Read<ProductionDetailResponse>(ProductionUrl)).Team.Where(e => e.Department.ToString() == department);
            foreach (var entry in entries)
                Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{ProductionUrl}/team/{entry.Id}")).StatusCode);
        }

        public Task<CastingResponse> Casting() => admin.Read<CastingResponse>(Url);

        public async Task<IReadOnlyList<CastPersonResponse>> People(string character) =>
            (await Casting()).Characters.Single(c => c.Name == character).People;

        public Task<HttpStatusCode> Cast(string character, params (Guid, CastingPart?)[] changes) => Cast(admin, character, changes);

        public async Task<HttpStatusCode> Cast(HttpClient client, string character, params (Guid, CastingPart?)[] changes) =>
            (await client.PutAsJsonAsync(Url, new CastCharacterRequest(character, changes.Select(c => new CastingChange(c.Item1, c.Item2)).ToList()),
                OrganizationHelpers.Json)).StatusCode;

        public async Task<HttpStatusCode> Add(string name, HttpClient? client = null) =>
            (await (client ?? admin).PostAsJsonAsync($"{Url}/characters", new { name })).StatusCode;

        public async Task<HttpStatusCode> Rename(Guid character, string name, HttpClient? client = null) =>
            (await (client ?? admin).PutAsJsonAsync($"{Url}/characters/{character}", new { name })).StatusCode;

        public async Task<HttpStatusCode> Delete(Guid character, HttpClient? client = null) =>
            (await (client ?? admin).DeleteAsync($"{Url}/characters/{character}")).StatusCode;

        public async Task<HttpStatusCode> Silent(Guid scene, string[] added, string[]? removed = null, HttpClient? client = null) =>
            (await (client ?? admin).PutAsJsonAsync($"{Url}/scenes/{scene}", new { added, removed = removed ?? [] })).StatusCode;
    }
}
