using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Productions;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using Npgsql;

namespace CueResolve.IntegrationTests;

/// <summary>What departments have to get done, who may change it, and what happens when people leave.</summary>
public class TaskTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_task_is_added_changed_and_deleted()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi");
        Assert.Equal(HttpStatusCode.NoContent, (await g.Post("  Find   a sword ", ravi, "2027-01-12", " Act 5 ")).StatusCode);
        var task = Assert.Single(await g.Tasks());
        Assert.Equal(
            new TaskResponse(task.Id, "Find a sword", Department.Props, TaskItemStatus.ToDo, new(2027, 1, 12), "Act 5", "Ravi", false, ravi), task);

        // Editing leaves the status alone, because someone may have moved the task since the form was opened.
        Assert.Equal(HttpStatusCode.NoContent, await g.Move(g.Admin, task.Id, "InProgress"));
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(task.Id, "Find two swords")).StatusCode);
        Assert.Equal(
            new TaskResponse(task.Id, "Find two swords", Department.Props, TaskItemStatus.InProgress, null, null, null, false, null),
            Assert.Single(await g.Tasks()));

        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync($"{g.Url}/{task.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.DeleteAsync($"{g.Url}/{task.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Put(task.Id, "Gone")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await g.Move(g.Admin, task.Id, "Done"));
        Assert.Empty(await g.Tasks());
    }

    [Fact]
    public async Task Two_people_editing_one_task_keep_both_changes()
    {
        var g = await NewGroup();
        var (ravi, asha) = (await g.AddPerson("Ravi"), await g.AddPerson("Asha"));
        var id = await g.Add("Swrod", ravi);
        var opened = Assert.Single(await g.Tasks());
        await g.Put(id, "Swrod", asha, "Blunt");
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(id, "Sword", ravi, opened: opened)).StatusCode);
        var task = Assert.Single(await g.Tasks());
        Assert.Equal(("Sword", "Asha", "Blunt"), (task.Title, task.AssigneeName, task.Note));
    }

    [Fact]
    public async Task Bad_details_are_refused()
    {
        var g = await NewGroup();
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Post(" ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Post(new string('x', TaskItem.TitleMaxLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Post("Sword", note: new string('x', TaskItem.NoteMaxLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Post("Sword", department: "Catering")).StatusCode);

        // Only people in this production's team.
        var other = await NewGroup();
        foreach (var contact in new[] { await g.Admin.CreateContact(g.Id, "Stranger"), await other.AddPerson("Foreign"), Guid.NewGuid() })
            Assert.Equal(HttpStatusCode.Conflict, (await g.Post("Sword", contact)).StatusCode);
        Assert.Empty(await g.Tasks());
        Assert.Equal(HttpStatusCode.NotFound, (await g.Admin.GetAsync($"/api/orgs/{g.Id}/productions/{Guid.NewGuid()}/tasks")).StatusCode);
        // A task is only reached through its own production.
        var task = await g.Add("Sword");
        Assert.Equal(HttpStatusCode.NotFound,
            (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{await g.CreateProduction("Macbeth")}/tasks/{task}")).StatusCode);
    }

    [Fact]
    public async Task Unfinished_ones_come_first_by_due_date_then_the_latest_finished()
    {
        var g = await NewGroup();
        var undated = await g.Add("Undated");
        var late = await g.Add("Late", dueOn: "2027-02-01");
        var soon = await g.Add("Soon", dueOn: "2027-01-01");
        var (first, last) = (await g.Add("Done first", dueOn: "2026-01-01"), await g.Add("Done last"));
        await g.Move(g.Admin, first, "Done");
        await g.Move(g.Admin, last, "Done");
        Assert.Equal([soon, late, undated, last, first], (await g.Tasks()).Select(t => t.Id));
        Assert.Equal(3, (await g.Admin.Read<ProductionDetailResponse>($"/api/orgs/{g.Id}/productions/{g.Production}")).OpenTasks);
    }

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Members_see_every_task_and_only_change_the_status_of_their_own(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        var (client, contact) = await g.AddMember(role, "Meera");
        var (theirs, own) = (await g.Add("Theirs", await g.AddPerson("Ravi")), await g.Add("Own", contact));

        var tasks = await client.Read<List<TaskResponse>>(g.Url);
        Assert.Equal([("Theirs", "Ravi", false), ("Own", "Meera", true)], tasks.Select(t => (t.Title, t.AssigneeName!, t.IsYours)));
        Assert.All(tasks, t => Assert.Equal(manages, t.ContactId is not null));

        var expected = manages ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden;
        Assert.Equal(HttpStatusCode.NoContent, await g.Move(client, own, "Done"));
        Assert.Equal(expected, await g.Move(client, theirs, "Done"));
        Assert.Equal(expected, (await client.PostAsJsonAsync(g.Url, Body("New"))).StatusCode);
        Assert.Equal(expected, (await client.PutAsJsonAsync(
            $"{g.Url}/{own}", new { from = Body("Own", contact), to = Body("Renamed", contact) })).StatusCode);

        // Given to someone else, it is no longer theirs to move.
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(own, "Own")).StatusCode);
        Assert.Equal(expected, await g.Move(client, own, "ToDo"));
        Assert.Equal(expected, (await client.DeleteAsync($"{g.Url}/{own}")).StatusCode);
    }

    [Fact]
    public async Task Own_tasks_are_the_next_unfinished_ones_in_current_productions()
    {
        var g = await NewGroup();
        var (meera, contact) = await g.AddMember(OrganizationRole.Cast, "Meera");
        var hamlet = g.Production;
        async Task<OwnTasksResponse> Own(HttpClient client) => await client.Read<OwnTasksResponse>($"/api/orgs/{g.Id}/my-tasks");

        await g.Add("Undated", contact);
        await g.Add("Late", contact, "2027-02-01");
        await g.Add("Not hers", await g.AddPerson("Ravi"), "2027-01-01");
        await g.Add("Nobody's");
        await g.Move(g.Admin, await g.Add("Done", contact, "2027-01-01"), "Done");
        var macbeth = g.Production = await g.CreateProduction("Macbeth");
        await g.AddToTeam(contact, "Props");
        await g.Add("Soon", contact, "2027-01-05");

        var own = await Own(meera);
        Assert.False(own.HasMore);
        Assert.Equal([("Soon", macbeth, "Macbeth"), ("Late", hamlet, "Hamlet"), ("Undated", hamlet, "Hamlet")],
            own.Tasks.Select(t => (t.Task.Title, t.ProductionId, t.ProductionTitle)));
        Assert.All(own.Tasks, t => Assert.True(t.Task is { IsYours: true, AssigneeName: "Meera", ContactId: null }));
        Assert.Empty((await Own(g.Admin)).Tasks);

        for (var i = 1; i <= TaskEndpoints.MaxOwnTasks - 2; i++) await g.Add($"Extra {i}", contact, $"2027-01-1{i}");
        own = await Own(meera);
        Assert.True(own.HasMore);
        Assert.Equal(["Soon", "Extra 1", "Extra 2", "Extra 3", "Late"], own.Tasks.Select(t => t.Task.Title));

        foreach (var status in new[] { "Finished", "Cancelled" })
        {
            Assert.True((await g.Admin.PutAsJsonAsync($"/api/orgs/{g.Id}/productions/{macbeth}",
                new { title = "Macbeth", description = (string?)null, status, opensOn = (string?)null, closesOn = (string?)null })).IsSuccessStatusCode);
            Assert.Equal(["Late", "Undated"], (await Own(meera)).Tasks.Select(t => t.Task.Title));
        }
    }

    [Fact]
    public async Task Leaving_the_team_frees_unfinished_tasks_and_keeps_finished_ones()
    {
        var g = await NewGroup();
        var ravi = await g.AddPerson("Ravi", "Props", "Set");
        var (open, done) = (await g.Add("Open", ravi), await g.Add("Done", ravi));
        await g.Move(g.Admin, done, "Done");

        await g.LeaveTeam("Props"); // Still in Set.
        Assert.All(await g.Tasks(), t => Assert.Equal("Ravi", t.AssigneeName));
        await g.LeaveTeam("Set");
        Assert.Equal([(open, null), (done, "Ravi")], (await g.Tasks()).Select(t => (t.Id, t.AssigneeName)));

        // The finished one can be edited without giving it to someone else, but not started again by someone who left.
        Assert.Equal(HttpStatusCode.NoContent, (await g.Put(done, "Done well", ravi)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Put(open, "Open", ravi)).StatusCode);
        await g.Move(g.Admin, done, "InProgress");
        Assert.All(await g.Tasks(), t => Assert.Null(t.AssigneeName));
    }

    [Fact]
    public async Task Tasks_follow_a_merge_and_outlive_a_deleted_contact()
    {
        var g = await NewGroup();
        var (ravi, duplicate) = (await g.AddPerson("Ravi"), await g.AddPerson("Ravi K"));
        await g.Add("Sword", duplicate);
        Assert.Equal(HttpStatusCode.NoContent, await g.Admin.Merge(g.Id, ravi, duplicate));
        Assert.Equal(ravi, Assert.Single(await g.Tasks()).ContactId);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/contacts/{ravi}")).StatusCode);
        Assert.Null(Assert.Single(await g.Tasks()).AssigneeName);

        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync($"/api/orgs/{g.Id}/productions/{g.Production}")).StatusCode);
    }

    [Fact]
    public async Task A_production_holds_a_limited_number()
    {
        var g = await NewGroup();
        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"""
                INSERT INTO "TaskItems" ("Id", "OrganizationId", "ProductionId", "Title", "Department", "Status", "CreatedAt")
                SELECT gen_random_uuid(), $1, $2, 'Task ' || n, 'Props', 'ToDo', now() FROM generate_series(1, {TaskEndpoints.MaxTasks - 1}) n
                """, connection)
            { Parameters = { new() { Value = g.Id }, new() { Value = g.Production } } };
            await command.ExecuteNonQueryAsync();
        }
        var answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => g.Post("One more")));
        Assert.Single(answers, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(2, answers.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task What_matters_is_in_the_activity_log_without_the_note()
    {
        var g = await NewGroup();
        await g.Post("Sword", note: "Secret supplier");
        var id = Assert.Single(await g.Tasks()).Id;
        await g.Put(id, "Long sword", note: "Secret supplier");
        await g.Put(id, "Long sword", note: "Secret supplier"); // Changes nothing.
        foreach (var status in new[] { "InProgress", "Done", "Done", "ToDo" }) await g.Move(g.Admin, id, status);
        await g.Admin.DeleteAsync($"{g.Url}/{id}");

        var answer = await g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity");
        Assert.DoesNotContain("Secret", answer);
        Assert.Equal(
            ["TaskDeleted", "TaskReopened", "TaskFinished", "TaskChanged", "TaskAdded"],
            System.Text.RegularExpressions.Regex.Matches(answer, "\"action\":\"(Task[A-Za-z]+)\"").Select(m => m.Groups[1].Value));
        Assert.Contains("\"subject\":\"Long sword\"", answer);
    }

    private static object Body(string title, Guid? contactId = null, string? dueOn = null, string? note = null, string department = "Props") =>
        new { title, department, contactId, dueOn, note };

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
        public string Url => $"/api/orgs/{id}/productions/{Production}/tasks";

        public async Task<Guid> CreateProduction(string title)
        {
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
                new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task<Guid> AddPerson(string name, params string[] departments)
        {
            var contact = await admin.CreateContact(id, name);
            foreach (var department in departments.DefaultIfEmpty("Props")) await AddToTeam(contact, department);
            return contact;
        }

        public async Task<(HttpClient Client, Guid Contact)> AddMember(OrganizationRole role, string name)
        {
            var client = await factory.Join(admin, id, role, name);
            var contact = (await admin.Contacts(id)).Single(c => c.Name == name).Id;
            await AddToTeam(contact, "Props");
            return (client, contact);
        }

        public async Task AddToTeam(Guid contactId, string department) =>
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync(
                $"/api/orgs/{id}/productions/{Production}/team", new { contactId, department, jobTitle = (string?)null })).StatusCode);

        public async Task LeaveTeam(string department)
        {
            var team = (await admin.Read<ProductionDetailResponse>($"/api/orgs/{id}/productions/{Production}")).Team;
            var entry = team.Single(e => e.Department.ToString() == department).Id;
            Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/orgs/{id}/productions/{Production}/team/{entry}")).StatusCode);
        }

        public Task<List<TaskResponse>> Tasks() => admin.Read<List<TaskResponse>>(Url);

        public Task<HttpResponseMessage> Post(
            string title, Guid? contactId = null, string? dueOn = null, string? note = null, string department = "Props") =>
            admin.PostAsJsonAsync(Url, Body(title, contactId, dueOn, note, department));

        public async Task<Guid> Add(string title, Guid? contactId = null, string? dueOn = null)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await Post(title, contactId, dueOn)).StatusCode);
            return (await Tasks()).Single(t => t.Title == title).Id;
        }

        /// <summary>Saves a form that was opened just now, or when the task still looked like this.</summary>
        public async Task<HttpResponseMessage> Put(
            Guid task, string title, Guid? contactId = null, string? note = null, TaskResponse? opened = null)
        {
            opened ??= (await Tasks()).SingleOrDefault(t => t.Id == task);
            var from = Body(opened?.Title ?? "Gone", opened?.ContactId, opened?.DueOn?.ToString("yyyy-MM-dd"), opened?.Note);
            return await admin.PutAsJsonAsync($"{Url}/{task}", new { from, to = Body(title, contactId, note: note) });
        }

        public async Task<HttpStatusCode> Move(HttpClient client, Guid task, string status) =>
            (await client.PutAsJsonAsync($"{Url}/{task}/status", new { status })).StatusCode;
    }
}
