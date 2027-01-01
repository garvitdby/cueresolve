using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Productions;
using CueResolve.Api.Scripts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scripts;
using Npgsql;
using static CueResolve.Domain.Scripts.ScriptLineKind;

namespace CueResolve.IntegrationTests;

/// <summary>Importing, correcting and publishing a script, and who sees what of it.</summary>
public class ScriptTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Hamlet = "SCENE I. Elsinore\n\nBernardo: Who's there?\nFrancisco: Nay, answer me.\nBernardo: Long live the king!";
    private const string AndherNagari = "पहला दृश्य\n\nमहंत : बच्चा नारायण दास!\nनारायण दास : गुरु जी महाराज!\nमहन्त : अच्छा।\nसूचना दो : ध्यान दें।";

    [Fact]
    public async Task A_script_is_previewed_imported_and_published()
    {
        var g = await NewGroup();
        var answer = await g.Admin.PostAsJsonAsync($"{g.Url}/preview", Import(AndherNagari));
        var preview = (await answer.Content.ReadFromJsonAsync<ScriptPreviewResponse>(OrganizationHelpers.Json))!;
        Assert.Equal((0, 1, 5, false), (preview.Acts, preview.Scenes, preview.Lines, preview.HasOldHindiFont));
        Assert.Equal(["महंत", "नारायण दास", "महन्त", "सूचना दो"], preview.Speakers.Select(s => s.Name));
        Assert.Null((await g.Script()).Draft); // Looking saves nothing.

        var id = await g.Import(AndherNagari, notNames: ["सूचना दो"], renames: [new("महन्त", "महंत")]);
        var script = await g.Script();
        Assert.Null(script.Version);
        Assert.Empty(script.Lines);
        Assert.Equal((id, ScriptVersionStatus.Draft), (script.Draft!.Id, script.Draft.Status));
        Assert.Equal(
            [(Scene, "पहला दृश्य", null), (Speech, "बच्चा नारायण दास!", "महंत"), (Speech, "गुरु जी महाराज!", "नारायण दास"),
                (Speech, "अच्छा।", "महंत"), (Speech, "सूचना दो : ध्यान दें।", "महंत")],
            (await g.Lines(id)).Select(l => (l.Kind, l.Text, l.Speaker)));

        Assert.Equal(HttpStatusCode.NoContent, await g.Publish(id));
        script = await g.Script();
        Assert.Equal((id, ScriptVersionStatus.Current), (script.Version!.Id, script.Version.Status));
        Assert.Equal(5, script.Lines.Count);
        Assert.Null(script.Draft);
        Assert.Equal(HttpStatusCode.NotFound, await g.Publish(id));
    }

    [Fact]
    public async Task A_new_import_replaces_the_script_only_when_published()
    {
        var g = await NewGroup();
        var first = await g.Import(Hamlet);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.PostAsJsonAsync($"{g.Url}/versions", Import(Hamlet))).StatusCode);
        await g.Publish(first);
        var second = await g.Import("Bernardo: New.");
        Assert.Equal(first, (await g.Script()).Version!.Id);

        // Both at once: one publishes, the other finds no draft.
        var answers = await Task.WhenAll(g.Publish(second), g.Publish(second));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NotFound], answers.Order());
        Assert.Equal("New.", Assert.Single((await g.Script()).Lines).Text);
        // Replaced ones can be read, but not corrected.
        var replaced = await g.Lines(first);
        Assert.Equal(4, replaced.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Change(first, replaced[1], new(Speech, "New", "Bernardo"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.DeleteAsync($"{g.Url}/versions/{second}")).StatusCode);

        var third = await g.Import(Hamlet);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync($"{g.Url}/versions/{third}")).StatusCode);
        Assert.Null((await g.Script()).Draft);
        Assert.Equal(second, (await g.Script()).Version!.Id);

        for (var i = 0; i < ScriptEndpoints.MaxVersions - 2; i++) await g.Publish(await g.Import(Hamlet));
        // The oldest one goes when another is published, and not for a draft that may be deleted again.
        var last = await g.Import(Hamlet);
        Assert.Equal(first, (await g.Admin.Read<ScriptComparisonResponse>($"{g.Url}/versions/{last}/comparison")).Deleted!.Id);
        Assert.Equal(4, (await g.Lines(first)).Count);
        await g.Publish(last);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.GetAsync($"{g.Url}/versions/{first}")).StatusCode);
        Assert.Equal((long)ScriptEndpoints.MaxVersions, await Count(g, "ScriptVersions"));
        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{g.Production}")).StatusCode);
        Assert.Equal(0L, await Count(g, "ScriptLines"));
    }

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Every_member_reads_the_script_and_only_some_see_drafts_or_change_it(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        var client = await factory.Join(g.Admin, g.Id, role);
        await g.Publish(await g.Import(Hamlet));
        var draft = await g.Import(AndherNagari);
        var script = await client.Read<ScriptResponse>(g.Url);
        Assert.Equal(4, script.Lines.Count);
        Assert.Equal(manages, script.Draft is not null);

        var line = (await g.Lines(draft))[1];
        var expected = manages ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
        Assert.Equal(expected, (await client.GetAsync($"{g.Url}/versions/{draft}")).StatusCode);
        Assert.Equal(expected, (await client.GetAsync($"{g.Url}/versions/{script.Version!.Id}")).StatusCode);
        foreach (var path in new[] { "", $"/{draft}/comparison", $"/{script.Version.Id}/cues" })
            Assert.Equal(expected, (await client.GetAsync($"{g.Url}/versions{path}")).StatusCode);
        Assert.Equal(manages ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden,
            (await client.PostAsync($"{g.Url}/versions/{draft}/restore", null)).StatusCode);
        Assert.Equal(expected, (await client.PostAsJsonAsync($"{g.Url}/preview", Import(Hamlet))).StatusCode);
        Assert.Equal(expected, (await g.Change(draft, line, new(Speech, "नया", "महंत"), client)).StatusCode);
        // Refused for the lines, not the person: the next one has another speaker.
        Assert.Equal(manages ? HttpStatusCode.Conflict : HttpStatusCode.Forbidden,
            (await client.PostAsync($"{g.Url}/versions/{draft}/lines/{line.Id}/join", null)).StatusCode);
        Assert.Equal(manages ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden, await g.Publish(draft, client));
    }

    [Fact]
    public async Task Lines_are_changed_split_joined_added_and_deleted()
    {
        var g = await NewGroup();
        var id = await g.Import(Hamlet);
        var lines = await g.Lines(id);

        var edit = await g.Changed(id, lines[1], new(Speech, "Who's\n\n there? ", "Bernardo"));
        Assert.Equal(["Who's", "there?"], edit.Lines.Select(l => l.Text));
        Assert.Equal(lines[1].Id, edit.Lines[0].Id);
        Assert.False(edit.IsRenumbered);

        edit = await Edited(await g.Admin.PostAsync($"{g.Url}/versions/{id}/lines/{lines[1].Id}/join", null));
        Assert.Equal("Who's there?", Assert.Single(edit.Lines).Text);
        Assert.NotNull(edit.RemovedId);

        // The next line is someone else's.
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.PostAsync($"{g.Url}/versions/{id}/lines/{lines[1].Id}/join", null)).StatusCode);

        await g.Changed(id, lines[2], new(Direction, "He waits.", "Ignored"));
        await Edited(await g.Add(id, lines[3].Id, new(Direction, "Exeunt", null)));
        await Edited(await g.Add(id, null, new(Act, "ACT I", null)));
        await Edited(await g.Admin.DeleteAsync($"{g.Url}/versions/{id}/lines/{lines[3].Id}"));
        Assert.Equal(
            [(Act, "ACT I", null), (Scene, "SCENE I. Elsinore", null), (Speech, "Who's there?", "Bernardo"), (Direction, "He waits.", null),
                (Direction, "Exeunt", null)],
            (await g.Lines(id)).Select(l => (l.Kind, l.Text, l.Speaker)));

        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.DeleteAsync($"{g.Url}/versions/{id}/lines/{lines[3].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Change(id, lines[3], new(Act, "x", null))).StatusCode);
        var last = (await g.Lines(id))[^1];
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.PostAsync($"{g.Url}/versions/{id}/lines/{last.Id}/join", null)).StatusCode);
        foreach (var bad in new ScriptLineRequest[] { new(Speech, "x", " "), new(Direction, " \n ", null), new(Direction, new('x', ScriptLine.TextMaxLength + 1), null) })
            Assert.Equal(HttpStatusCode.BadRequest, (await g.Change(id, last, bad)).StatusCode);
    }

    [Fact]
    public async Task Adding_in_one_place_over_and_over_keeps_the_order()
    {
        var g = await NewGroup();
        var id = await g.Import(Hamlet);
        var first = (await g.Lines(id))[0];
        var isRenumbered = false;
        for (var i = 0; i < 12; i++)
            isRenumbered |= (await Edited(await g.Add(id, first.Id, new(Direction, $"New {i}", null)))).IsRenumbered;
        Assert.True(isRenumbered);
        var lines = await g.Lines(id);
        Assert.Equal(Enumerable.Range(0, 12).Reverse().Select(i => $"New {i}"), lines.Skip(1).Take(12).Select(l => l.Text));
        Assert.Equal(["SCENE I. Elsinore", "Who's there?", "Nay, answer me.", "Long live the king!"],
            lines.Where(l => !l.Text.StartsWith("New")).Select(l => l.Text));
        Assert.Equal(lines.Count, lines.Select(l => l.Position).Distinct().Count());
    }

    [Fact]
    public async Task Two_people_correcting_one_line_keep_both_changes()
    {
        var g = await NewGroup();
        var id = await g.Import(Hamlet);
        var opened = (await g.Lines(id))[1];
        await g.Changed(id, opened, new(Speech, opened.Text, "Marcellus"));
        await g.Changed(id, opened, new(Speech, "Who is there?", opened.Speaker));
        var line = (await g.Lines(id))[1];
        Assert.Equal(("Who is there?", "Marcellus"), (line.Text, line.Speaker));
        // The text itself changed since the form was opened.
        Assert.Equal(HttpStatusCode.Conflict, (await g.Change(id, opened, new(Speech, "Who?", opened.Speaker))).StatusCode);
        Assert.Equal("Who is there?", (await g.Lines(id))[1].Text);

        Assert.Equal(HttpStatusCode.NoContent, await g.Rename(id, "Marcellus", "Bernardo "));
        Assert.Equal(HttpStatusCode.NotFound, await g.Rename(id, "Marcellus", "Bernardo"));
        Assert.Equal(HttpStatusCode.BadRequest, await g.Rename(id, "Bernardo", " . "));
        Assert.Equal(["Bernardo", "Francisco"], (await g.Lines(id)).Select(l => l.Speaker).OfType<string>().Distinct());
    }

    [Fact]
    public async Task Bad_files_and_foreign_versions_are_refused()
    {
        var g = await NewGroup();
        foreach (var (name, text) in new[] { ("a.txt", " "), ("a.fdx", "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a \"b\">]><FinalDraft/>") })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await g.Admin.PostAsJsonAsync($"{g.Url}/preview", Import(text, name))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await g.Admin.PostAsJsonAsync($"{g.Url}/versions", Import(text, name))).StatusCode);
        }
        var id = await g.Import(Hamlet);
        // A version is only reached through its own production, and lines only through their own version.
        var other = await g.CreateProduction("Macbeth");
        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.GetAsync($"/api/orgs/{g.Id}/productions/{other}/script/versions/{id}")).StatusCode);
        var foreign = await NewGroup();
        var foreignLine = (await foreign.Lines(await foreign.Import(Hamlet)))[0];
        Assert.Equal(HttpStatusCode.NotFound, (await g.Change(id, foreignLine, new(Act, "Mine", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Add(id, foreignLine.Id, new(Act, "Mine", null))).StatusCode);
    }

    [Fact]
    public async Task The_activity_log_names_the_production_but_never_the_text()
    {
        var g = await NewGroup();
        await g.Admin.DeleteAsync($"{g.Url}/versions/{await g.Import(Hamlet)}");
        var id = await g.Import(Hamlet);
        var lines = await g.Lines(id);
        await g.Changed(id, lines[1], new(Speech, "Before publishing", "Bernardo"));
        await g.Publish(id);
        await g.Changed(id, lines[2], new(Speech, "Once", "Francisco"));
        await g.Changed(id, lines[3], new(Speech, "Twice", "Bernardo"));

        var answer = await g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity");
        Assert.Equal(
            ["ScriptCorrected", "ScriptPublished", "ScriptImported", "ScriptDraftDeleted", "ScriptImported"],
            System.Text.RegularExpressions.Regex.Matches(answer, "\"action\":\"(Script[A-Za-z]+)\"").Select(m => m.Groups[1].Value));
        Assert.DoesNotContain("king", answer);
        Assert.DoesNotContain("Once", answer);
    }

    [Fact]
    public async Task A_draft_without_lines_is_not_published()
    {
        var g = await NewGroup();
        var id = await g.Import("Ram: Alone.");
        Assert.Null((await g.Admin.Read<ScriptComparisonResponse>($"{g.Url}/versions/{id}/comparison")).Current);
        await g.Admin.DeleteAsync($"{g.Url}/versions/{id}/lines/{(await g.Lines(id))[0].Id}");
        Assert.Equal(HttpStatusCode.Conflict, await g.Publish(id));
    }

    private static ImportScriptRequest Import(string text, string name = "play.txt") => new(name, text, [], []);

    private static async Task<ScriptEditResponse> Edited(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ScriptEditResponse>(OrganizationHelpers.Json))!;
    }

    private async Task<long> Count(Group g, string table)
    {
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"""SELECT count(*) FROM "{table}" WHERE "OrganizationId" = $1""", connection)
        { Parameters = { new() { Value = g.Id } } };
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<Group> NewGroup()
    {
        var admin = await factory.NewUser("Admin");
        var group = new Group(admin, await admin.CreateOrganization());
        group.Production = await group.CreateProduction("Hamlet");
        return group;
    }

    private class Group(HttpClient admin, Guid id)
    {
        public HttpClient Admin => admin;
        public Guid Id => id;
        public Guid Production { get; set; }
        public string Url => $"/api/orgs/{id}/productions/{Production}/script";

        public async Task<Guid> CreateProduction(string title)
        {
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
                new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public Task<ScriptResponse> Script() => admin.Read<ScriptResponse>(Url);

        public async Task<IReadOnlyList<ScriptLineResponse>> Lines(Guid version) =>
            (await admin.Read<ScriptVersionDetailResponse>($"{Url}/versions/{version}")).Lines;

        public async Task<Guid> Import(string text, string[]? notNames = null, RenameSpeakerRequest[]? renames = null)
        {
            var response = await admin.PostAsJsonAsync($"{Url}/versions", new ImportScriptRequest("play.txt", text, notNames ?? [], renames ?? []));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<CreatedScriptResponse>(OrganizationHelpers.Json))!.VersionId;
        }

        public async Task<HttpStatusCode> Publish(Guid version, HttpClient? client = null) =>
            (await (client ?? admin).PostAsync($"{Url}/versions/{version}/publish", null)).StatusCode;

        public async Task<HttpStatusCode> Rename(Guid version, string from, string to) =>
            (await admin.PutAsJsonAsync($"{Url}/versions/{version}/speakers", new { from, to })).StatusCode;

        public Task<HttpResponseMessage> Add(Guid version, Guid? afterId, ScriptLineRequest line) =>
            admin.PostAsJsonAsync($"{Url}/versions/{version}/lines", new AddScriptLineRequest(afterId, line), OrganizationHelpers.Json);

        /// <summary>Saves a form that was opened when the line looked like this.</summary>
        public Task<HttpResponseMessage> Change(Guid version, ScriptLineResponse opened, ScriptLineRequest to, HttpClient? client = null) =>
            (client ?? admin).PutAsJsonAsync($"{Url}/versions/{version}/lines/{opened.Id}",
                new ScriptLineChangeRequest(new(opened.Kind, opened.Text, opened.Speaker), to), OrganizationHelpers.Json);

        public async Task<ScriptEditResponse> Changed(Guid version, ScriptLineResponse opened, ScriptLineRequest to) =>
            await Edited(await Change(version, opened, to));
    }
}
