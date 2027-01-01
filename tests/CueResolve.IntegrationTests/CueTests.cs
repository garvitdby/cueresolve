using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Productions;
using CueResolve.Api.Scripts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scripts;
using Npgsql;
using static CueResolve.Domain.Scripts.CuePlace;
using static CueResolve.Domain.Scripts.CueType;

namespace CueResolve.IntegrationTests;

/// <summary>Cues on the lines of a script, who may change them, and what correcting the script does to them.</summary>
public class CueTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Play = "Scene 1\n\nRam: Who is there?\nRam: Speak!\nSita: Me.";

    [Fact]
    public async Task A_cue_is_added_changed_and_deleted()
    {
        var g = await NewGroup();
        var lines = await g.Lines();
        Assert.Equal(HttpStatusCode.NoContent, await g.Add(new(lines[1].Id, Light, 12.5m, After, "  there ", " Ready ", "")));
        var cue = Assert.Single(await g.Cues());
        Assert.Equal(new CueResponse(cue.Id, lines[1].Id, Light, 12.5m, After, "there", "Ready", null, null), cue);

        Assert.Equal(HttpStatusCode.NoContent, await g.Change(cue, Of(cue) with { LineId = lines[2].Id, Number = 13, Word = null, GoNote = "Slow fade" }));
        cue = Assert.Single(await g.Cues());
        Assert.Equal((lines[2].Id, 13m, null, "Ready", "Slow fade"), (cue.LineId, cue.Number, cue.Word, cue.StandbyNote, cue.GoNote));

        Assert.Equal(HttpStatusCode.NoContent, await g.Delete(cue.Id));
        Assert.Equal(HttpStatusCode.NotFound, await g.Delete(cue.Id));
        Assert.Equal(HttpStatusCode.NotFound, await g.Change(cue, Of(cue) with { Number = 1 }));
        Assert.Empty(await g.Cues());
    }

    [Fact]
    public async Task Numbers_are_unique_for_a_type()
    {
        var g = await NewGroup();
        var line = (await g.Lines())[1].Id;
        // The same one sent twice at once is there once.
        var answers = await Task.WhenAll(g.Add(new(line, Light, 1, Before, null, null, null)), g.Add(new(line, Light, 1.0m, Before, null, null, null)));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], answers.Order());
        Assert.Equal(HttpStatusCode.NoContent, await g.Add(new(line, Sound, 1, Before, null, null, null)));
        Assert.Equal(HttpStatusCode.NoContent, await g.Add(new(line, Light, 1.5m, Before, null, null, null)));

        var cues = await g.Cues();
        var sound = cues.Single(c => c.Type == Sound);
        Assert.Equal(HttpStatusCode.Conflict, await g.Change(sound, Of(sound) with { Type = Light }));
        Assert.Equal(HttpStatusCode.NoContent, await g.Change(sound, Of(sound) with { Type = Light, Number = 2 }));
        Assert.Equal([1, 1.5m, 2], (await g.Cues()).Select(c => c.Number));

        foreach (var number in new[] { 0, -1, 1.234m, 10_000 })
            Assert.Equal(HttpStatusCode.BadRequest, await g.Add(new(line, Light, number, Before, null, null, null)));
        Assert.Equal(HttpStatusCode.BadRequest, await g.Add(new(line, Light, 3, Before, new('x', Cue.WordMaxLength + 1), null, null)));
    }

    [Fact]
    public async Task Two_people_editing_one_cue_keep_both_changes()
    {
        var g = await NewGroup();
        await g.Add(new((await g.Lines())[1].Id, Light, 1, Before, null, null, null));
        var opened = Assert.Single(await g.Cues());
        await g.Change(opened, Of(opened) with { StandbyNote = "Asha" });
        await g.Change(opened, Of(opened) with { GoNote = "Ravi", Number = 2 });
        var cue = Assert.Single(await g.Cues());
        Assert.Equal(("Asha", "Ravi", 2m), (cue.StandbyNote, cue.GoNote, cue.Number));
    }

    [Fact]
    public async Task Correcting_the_script_keeps_cues_in_their_place()
    {
        var g = await NewGroup();
        var lines = await g.Lines();
        await g.Add(new(lines[1].Id, Light, 1, Before, null, null, null));
        await g.Add(new(lines[1].Id, Light, 2, Before, "there", null, null));
        await g.Add(new(lines[1].Id, Light, 3, After, null, null, null));

        // Nothing may move or vanish without anyone noticing.
        Assert.Equal(HttpStatusCode.Conflict, await g.Join(lines[1].Id));
        Assert.Equal(HttpStatusCode.Conflict, await g.DeleteLine(lines[1].Id));
        Assert.Equal(3, (await g.Cues()).Count);

        var line = lines[1];
        var split = new ScriptLineChangeRequest(new(line.Kind, line.Text, line.Speaker), new(line.Kind, "Who is\nthere\nor here?", line.Speaker));
        Assert.Equal(HttpStatusCode.OK,
            (await g.Admin.PutAsJsonAsync($"{await g.VersionUrl()}/lines/{line.Id}", split, OrganizationHelpers.Json)).StatusCode);
        var texts = (await g.Lines()).ToDictionary(l => l.Id, l => l.Text);
        Assert.Equal(["Who is", "there", "or here?"], (await g.Cues()).Select(c => texts[c.LineId]));

        // Nothing stands between these two, and the cue before the first stays before it.
        await g.Add(new(lines[2].Id, Sound, 1, Before, null, null, null));
        Assert.Equal(HttpStatusCode.Conflict, await g.Join(lines[2].Id)); // Another speaker.
        var sound = (await g.Cues()).Single(c => c.Type == Sound);
        await g.Delete(sound.Id);
        var last = (await g.Lines()).Single(l => l.Text == "or here?");
        foreach (var cue in (await g.Cues()).Where(c => c.Number > 1)) await g.Delete(cue.Id);
        Assert.Equal(HttpStatusCode.OK, await g.Join(lines[1].Id));
        Assert.Equal(HttpStatusCode.OK, await g.DeleteLine(last.Id));
        Assert.Equal(lines[1].Id, Assert.Single(await g.Cues()).LineId);
    }

    [Fact]
    public async Task Cues_follow_the_script_to_a_new_version()
    {
        var g = await NewGroup();
        var old = await g.Lines();
        var first = (await g.Script()).Version!.Id;
        await g.Add(new(old[1].Id, Light, 1, Before, "there", "Ready", null));
        await g.Add(new(old[2].Id, Light, 2, After, null, null, null));
        await g.Add(new(old[3].Id, Sound, 1, Before, null, null, "Loud"));

        var draft = await g.Import("Scene 1\n\nRam: Who is there tonight?\nSita: Me.\nRavi: And I.");
        // Cues belong to the published script only.
        var next = (await g.Admin.Read<ScriptVersionDetailResponse>($"{g.ProductionUrl}/script/versions/{draft}")).Lines;
        Assert.Equal(HttpStatusCode.NotFound, await g.Add(new(next[1].Id, Light, 3, Before, null, null, null)));
        var cue = (await g.Cues())[0];
        Assert.Equal(HttpStatusCode.NotFound, await g.Change(cue, Of(cue) with { LineId = next[1].Id }));

        // What will happen is told first, and looking changes nothing.
        var comparison = await g.Admin.Read<ScriptComparisonResponse>($"{g.ProductionUrl}/script/versions/{draft}/comparison");
        Assert.Equal((first, 1, 1, 1, 3, null),
            (comparison.Current!.Id, comparison.Added, comparison.Changed, comparison.Removed, comparison.Cues, comparison.Deleted));
        Assert.Equal([("Who is there?", "Who is there tonight?"), ("Speak!", null), (null, "And I.")],
            comparison.Changes.Select(c => (c.Before?.Text, c.After?.Text)));
        Assert.Equal(new CueNameResponse(Light, 1), Assert.Single(comparison.Changes[0].Cues));
        Assert.Equal(new LostCueResponse(Light, 2, "Ram: Speak!"), Assert.Single(comparison.LostCues));
        Assert.All(await g.Cues(), c => Assert.Null(c.LostLine));

        // Refused when something changed since the person looked.
        await g.Change(cue, Of(cue) with { GoNote = "Now" });
        Assert.Equal(HttpStatusCode.Conflict, await g.Publish(draft, comparison.State));
        await g.Change((await g.Cues()).Single(c => c.Id == cue.Id), Of(cue));
        comparison = await g.Admin.Read<ScriptComparisonResponse>($"{g.ProductionUrl}/script/versions/{draft}/comparison");
        Assert.Equal(HttpStatusCode.NoContent, await g.Publish(draft, comparison.State));
        var cues = await g.Cues();
        Assert.Equal(
            [(Light, 1m, next[1].Id, "there", "Ready", null, null), (Light, 2m, next[1].Id, null, null, null, "Ram: Speak!"),
                (Sound, 1m, next[2].Id, null, null, "Loud", null)],
            cues.OrderBy(c => c.Type).ThenBy(c => c.Number).Select(c => (c.Type, c.Number, c.LineId, c.Word, c.StandbyNote, c.GoNote, c.LostLine)));
        // The replaced version keeps its own.
        var kept = await g.Admin.Read<List<CueResponse>>($"{g.ProductionUrl}/script/versions/{first}/cues");
        Assert.Equal(old.Skip(1).Select(l => l.Id).Order(), kept.Select(c => c.LineId).Order());
        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.GetAsync($"{g.ProductionUrl}/script/versions/{draft}/comparison")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync(g.ProductionUrl)).StatusCode);
    }

    [Fact]
    public async Task A_cue_that_needs_a_place_waits_until_it_gets_one()
    {
        var g = await NewGroup();
        await g.Add(new((await g.Lines())[2].Id, Light, 1, After, null, null, null));
        await g.Publish(await g.Import("Scene 1\n\nRam: Who is there?\nRam: Hello again\nSita: Me."));
        var lines = await g.Lines();
        var cue = Assert.Single(await g.Cues());
        Assert.Equal((lines[1].Id, "Ram: Speak!"), (cue.LineId, cue.LostLine));

        // Other changes, also from a page that does not know it has no place, do not give it one.
        Assert.Equal(HttpStatusCode.NoContent, await g.Change(cue, Of(cue) with { GoNote = "Slow" }));
        Assert.Equal("Ram: Speak!", Assert.Single(await g.Cues()).LostLine);
        // It is not really on this line, so the line can be joined, but not deleted.
        Assert.Equal(HttpStatusCode.OK, await g.Join(lines[1].Id));
        Assert.Equal(HttpStatusCode.Conflict, await g.DeleteLine(lines[1].Id));

        // It still waits after another version.
        await g.Publish(await g.Import(Play.Replace("Ram: Speak!\n", "")));
        lines = await g.Lines();
        cue = Assert.Single(await g.Cues());
        Assert.Equal("Ram: Speak!", cue.LostLine);

        Assert.Equal(HttpStatusCode.NoContent, await g.Change(cue, Of(cue) with { LineId = lines[2].Id }, givesPlace: true));
        Assert.Equal(HttpStatusCode.Conflict, await g.Change(cue, Of(cue) with { LineId = lines[1].Id }, givesPlace: true));
        cue = Assert.Single(await g.Cues());
        Assert.Equal((lines[2].Id, null, "Slow"), (cue.LineId, cue.LostLine, cue.GoNote));
    }

    [Fact]
    public async Task A_replaced_version_can_be_restored_with_its_cues()
    {
        var g = await NewGroup();
        await g.Add(new((await g.Lines())[1].Id, Light, 1, Before, null, null, null));
        var first = (await g.Script()).Version!.Id;
        var second = await g.Import("Ravi: Something else");
        Assert.Equal(HttpStatusCode.NotFound, await g.Restore(second));
        await g.Publish(second);
        await g.Delete(Assert.Single(await g.Cues()).Id);

        // Both at once: one restores it, the other finds it published.
        var answers = await Task.WhenAll(g.Restore(first), g.Restore(first));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NotFound], answers.Order());
        Assert.Equal(first, (await g.Script()).Version!.Id);
        Assert.Equal((await g.Lines())[1].Id, Assert.Single(await g.Cues()).LineId);
        var versions = await g.Admin.Read<List<ScriptVersionResponse>>($"{g.ProductionUrl}/script/versions");
        Assert.Equal([(first, ScriptVersionStatus.Current), (second, ScriptVersionStatus.Replaced)], versions.Select(v => (v.Id, v.Status)));
        Assert.Contains("ScriptRestored", await g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity"));
    }

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Every_member_reads_cues_and_only_some_change_them(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        var client = await factory.Join(g.Admin, g.Id, role);
        var request = new CueRequest((await g.Lines())[1].Id, Light, 1, Before, null, null, null);
        await g.Add(request);
        var cue = Assert.Single(await client.Read<List<CueResponse>>(g.Url));
        var expected = manages ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden;
        Assert.Equal(expected, await g.Add(request with { Number = 2 }, client));
        Assert.Equal(expected, await g.Change(cue, request with { Number = 3 }, client));
        Assert.Equal(expected, await g.Delete(cue.Id, client));
    }

    [Fact]
    public async Task Cues_are_limited_reached_through_their_production_and_logged_without_notes()
    {
        var g = await NewGroup();
        var line = (await g.Lines())[1].Id;
        await g.Add(new(line, Light, 1, Before, "Secretword", "Secretnote", null));
        var cue = Assert.Single(await g.Cues());
        var log = await g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity");
        Assert.Contains("CuesChanged", log);
        Assert.DoesNotContain("Secret", log);

        var other = await g.CreateProduction("Macbeth");
        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{other}/cues/{cue.Id}")).StatusCode);
        Assert.Empty(await g.Admin.Read<List<CueResponse>>($"/api/orgs/{g.Id}/productions/{other}/cues"));

        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"""
                INSERT INTO "Cues" ("Id", "OrganizationId", "VersionId", "LineId", "Type", "Number", "Place")
                SELECT gen_random_uuid(), "OrganizationId", "VersionId", "Id", 'Sound', n, 'Before'
                FROM "ScriptLines", generate_series(1, {CueEndpoints.MaxCues - 1}) n WHERE "Id" = $1
                """, connection)
            { Parameters = { new() { Value = line } } };
            await command.ExecuteNonQueryAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, await g.Add(new(line, Light, 2, Before, null, null, null)));
    }

    private static CueRequest Of(CueResponse c) => new(c.LineId, c.Type, c.Number, c.Place, c.Word, c.StandbyNote, c.GoNote);

    private async Task<Group> NewGroup()
    {
        var admin = await factory.NewUser("Admin");
        var group = new Group(admin, await admin.CreateOrganization());
        group.Production = await group.CreateProduction("Hamlet");
        Assert.Equal(HttpStatusCode.NoContent, await group.Publish(await group.Import(Play)));
        return group;
    }

    private class Group(HttpClient admin, Guid id)
    {
        public HttpClient Admin => admin;
        public Guid Id => id;
        public Guid Production { get; set; }
        public string ProductionUrl => $"/api/orgs/{id}/productions/{Production}";
        public string Url => $"{ProductionUrl}/cues";

        public async Task<Guid> CreateProduction(string title)
        {
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
                new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task<Guid> Import(string text)
        {
            var response = await admin.PostAsJsonAsync($"{ProductionUrl}/script/versions", new ImportScriptRequest("play.txt", text, [], []));
            return (await response.Content.ReadFromJsonAsync<CreatedScriptResponse>(OrganizationHelpers.Json))!.VersionId;
        }

        public async Task<HttpStatusCode> Publish(Guid version, string? reviewed = null) =>
            (await admin.PostAsync($"{ProductionUrl}/script/versions/{version}/publish{(reviewed is null ? "" : $"?reviewed={reviewed}")}", null)).StatusCode;

        public async Task<IReadOnlyList<ScriptLineResponse>> Lines() => (await admin.Read<ScriptResponse>($"{ProductionUrl}/script")).Lines;

        public Task<ScriptResponse> Script() => admin.Read<ScriptResponse>($"{ProductionUrl}/script");

        public async Task<HttpStatusCode> Restore(Guid version) =>
            (await admin.PostAsync($"{ProductionUrl}/script/versions/{version}/restore", null)).StatusCode;

        public async Task<string> VersionUrl() =>
            $"{ProductionUrl}/script/versions/{(await admin.Read<ScriptResponse>($"{ProductionUrl}/script")).Version!.Id}";

        public async Task<HttpStatusCode> Join(Guid line) => (await admin.PostAsync($"{await VersionUrl()}/lines/{line}/join", null)).StatusCode;

        public async Task<HttpStatusCode> DeleteLine(Guid line) => (await admin.DeleteAsync($"{await VersionUrl()}/lines/{line}")).StatusCode;

        public Task<List<CueResponse>> Cues() => admin.Read<List<CueResponse>>(Url);

        public async Task<HttpStatusCode> Add(CueRequest cue, HttpClient? client = null) =>
            (await (client ?? admin).PostAsJsonAsync(Url, cue, OrganizationHelpers.Json)).StatusCode;

        /// <summary>Saves a form that was opened when the cue looked like this.</summary>
        public async Task<HttpStatusCode> Change(CueResponse opened, CueRequest to, HttpClient? client = null, bool givesPlace = false) =>
            (await (client ?? admin).PutAsJsonAsync($"{Url}/{opened.Id}", new CueChangeRequest(Of(opened), to, givesPlace), OrganizationHelpers.Json)).StatusCode;

        public async Task<HttpStatusCode> Delete(Guid cue, HttpClient? client = null) =>
            (await (client ?? admin).DeleteAsync($"{Url}/{cue}")).StatusCode;
    }
}
