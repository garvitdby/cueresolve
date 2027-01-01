using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Productions;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Domain.Scheduling;

namespace CueResolve.IntegrationTests;

/// <summary>Who came to an event and what happened there. Only for the three manager roles.</summary>
public class ReportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly ReportDetails Empty = new(null, null, null, null, null);

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.Crew, false)]
    public async Task Only_managers_read_and_write(OrganizationRole role, bool manages)
    {
        var g = await NewGroup();
        await g.Ok(g.Attend(g.Ravi, Attendance.Absent));
        await g.Ok(g.Save(Empty, Empty with { Incidents = "Ravi fell" }));
        await g.Ok(g.AddNote("Fix the lamp"));
        var note = (await g.Report()).Notes.Single().Id;

        var client = await factory.Join(g.Admin, g.Id, role, "Someone");
        async Task Check(Task<HttpResponseMessage> answer) =>
            Assert.Equal(manages, (await answer).StatusCode != HttpStatusCode.Forbidden);
        await Check(client.GetAsync($"{g.EventUrl}/report"));
        await Check(client.GetAsync($"{g.ProductionUrl}/reports"));
        await Check(g.Attend(g.Ravi, Attendance.Late, 5, client));
        await Check(client.PostAsync($"{g.EventUrl}/attendance/rest-present", null));
        await Check(g.Save(Empty, Empty with { Notes = "x" }, client));
        await Check(g.AddNote("x", client));
        await Check(client.PostAsJsonAsync($"{g.EventUrl}/report/notes/{note}/task", Group.Task("Lamp")));
        await Check(client.DeleteAsync($"{g.EventUrl}/report/notes/{note}"));
        if (manages) return;

        // Nothing of it is in what they can read.
        var day = DateTime.UtcNow.AddHours(5.5);
        foreach (var url in new[]
        {
            $"/api/orgs/{g.Id}/events?from={day.AddDays(-3):yyyy-MM-dd}&to={day.AddDays(3):yyyy-MM-dd}", $"{g.EventUrl}/call-sheet",
            $"/api/orgs/{g.Id}/my-schedule", g.ProductionUrl, $"{g.ProductionUrl}/tasks", $"/api/orgs/{g.Id}/overview",
        })
        {
            var text = await client.GetStringAsync(url);
            foreach (var secret in new[] { "Absent", "Ravi fell", "Fix the lamp", "\"hasReport\":true", "\"hasReport\":false", "attendance" })
                Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Attendance_is_recorded_per_person()
    {
        var g = await NewGroup();
        Assert.False((await g.Event()).HasReport);
        await g.Ok(g.Attend(g.Ravi, Attendance.Late, 20));
        await g.Ok(g.Admin.PostAsync($"{g.EventUrl}/attendance/rest-present", null));
        Assert.Equal([("Asha", Attendance.Present, null), ("Ravi", Attendance.Late, 20)], await g.People());
        Assert.True((await g.Event()).HasReport);

        // Minutes belong only to someone who was late.
        await g.Ok(g.Attend(g.Ravi, Attendance.Excused, 20));
        await g.Ok(g.Attend(g.Asha, null));
        Assert.Equal([("Asha", null, null), ("Ravi", Attendance.Excused, null)], await g.People());
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Attend(g.Ravi, Attendance.Late, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await g.Attend(Guid.NewGuid(), Attendance.Present)).StatusCode);

        var log = await g.Admin.GetStringAsync($"/api/orgs/{g.Id}/activity");
        Assert.Equal(2, log.Split("ReportChanged").Length); // Once an hour, whatever was done.
    }

    [Fact]
    public async Task It_opens_with_the_earliest_call_and_not_for_a_cancelled_event()
    {
        var g = await NewGroup(startsInHours: 2);
        Assert.False((await g.Report()).IsOpen);
        foreach (var refused in new[] { g.Attend(g.Ravi, Attendance.Present), g.Save(Empty, Empty with { Notes = "x" }), g.AddNote("x") })
            Assert.Equal(HttpStatusCode.Conflict, (await refused).StatusCode);

        // Ravi is called three hours earlier, for make-up.
        await g.Ok(g.Put(callTimes: [new(g.Ravi, -180)]));
        Assert.True((await g.Report()).IsOpen);
        await g.Ok(g.Attend(g.Ravi, Attendance.Present));

        // Asha's own call is still ahead.
        await g.Ok(g.Admin.PostAsync($"{g.EventUrl}/attendance/rest-present", null));
        Assert.Contains(("Asha", null, null), await g.People());

        // A delay can be announced on the day itself.
        var starts = (await g.Report()).StartsAt;
        var delayed = await g.Put(hoursLater: 1.5);
        Assert.Equal(starts.AddHours(1.5).Date == starts.Date ? HttpStatusCode.NoContent : HttpStatusCode.Conflict, delayed.StatusCode);
        await g.Ok(g.Put());

        await g.Ok(g.Admin.PutAsJsonAsync($"{g.EventUrl}/cancellation", new { isCancelled = true }));
        Assert.Equal(HttpStatusCode.Conflict, (await g.Attend(g.Ravi, Attendance.Late)).StatusCode);
        await g.Ok(g.Attend(g.Ravi, null));
    }

    [Fact]
    public async Task What_was_recorded_is_not_lost_by_editing_the_event()
    {
        var g = await NewGroup();
        await g.Ok(g.Attend(g.Ravi, Attendance.Present));
        var refused = await g.Put(calls: [g.Asha]);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Ravi", await refused.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await g.Put(hoursLater: 48)).StatusCode);
        await g.Ok(g.Put(hoursLater: -1));
        await g.Ok(g.Attend(g.Ravi, null));
        await g.Ok(g.Put(calls: [g.Asha]));
        await g.Ok(g.Put(hoursLater: 48));
    }

    [Fact]
    public async Task Two_people_writing_do_not_undo_each_other()
    {
        var g = await NewGroup();
        var starts = (await g.Report()).StartsAt;
        await g.Ok(g.Save(Empty, Empty with { WorkDone = " Scene 1 ", StartedAt = starts.AddMinutes(10) }));
        await g.Ok(g.Save(Empty, Empty with { Incidents = "None" }));
        Assert.Equal(new ReportDetails(starts.AddMinutes(10), null, "Scene 1", null, "None"), (await g.Report()).Report);

        // Both wrote in the same field, so the second has to look first.
        Assert.Equal(HttpStatusCode.Conflict, (await g.Save(Empty, Empty with { WorkDone = "Scene 2" })).StatusCode);

        // A corrected date takes the actual times along.
        await g.Ok(g.Put(hoursLater: -48));
        Assert.Equal(starts.AddMinutes(10).AddDays(-2), (await g.Report()).Report.StartedAt);
        await g.Ok(g.Put());

        var now = (await g.Report()).Report;
        Assert.Equal(HttpStatusCode.Conflict, (await g.Save(now, now with { EndedAt = starts.AddMinutes(5) })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Save(now, now with { EndedAt = starts.AddDays(5) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.Save(now, now with { Notes = new string('x', RehearsalReport.TextMaxLength + 1) })).StatusCode);

        var listed = Assert.Single((await g.Admin.Read<ReportListResponse>($"{g.ProductionUrl}/reports")).Reports);
        Assert.Equal((2, 0, true), (listed.Called, listed.Present, listed.HasIncidents));

        // An emptied report is no report.
        await g.Ok(g.Save(now, Empty));
        Assert.Empty((await g.Admin.Read<ReportListResponse>($"{g.ProductionUrl}/reports")).Reports);
    }

    [Fact]
    public async Task Notes_become_tasks()
    {
        var g = await NewGroup();
        Assert.Equal(HttpStatusCode.BadRequest, (await g.AddNote("  ")).StatusCode);
        await g.Ok(g.AddNote("The lamp flickers"));
        var note = (await g.Report()).Notes.Single();
        await g.Ok(g.Admin.PutAsJsonAsync($"{g.EventUrl}/report/notes/{note.Id}", new
        {
            from = new { department = "Props", text = "The lamp flickers" },
            to = new { department = "Props", text = "The left lamp flickers" },
        }));
        // Someone with the older text open can still move it, but not replace the text.
        Task<HttpResponseMessage> Older(string department, string text) => g.Admin.PutAsJsonAsync($"{g.EventUrl}/report/notes/{note.Id}",
            new { from = new { department = "Props", text = "The lamp flickers" }, to = new { department, text } });
        await g.Ok(Older("Lights", "The lamp flickers"));
        Assert.Equal(HttpStatusCode.Conflict, (await Older("Props", "Other")).StatusCode);
        var task = $"{g.EventUrl}/report/notes/{note.Id}/task";
        await g.Ok(g.Admin.PostAsJsonAsync(task, Group.Task("Check the left lamp")));
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.PostAsJsonAsync(task, Group.Task("Again"))).StatusCode);
        note = (await g.Report()).Notes.Single();
        Assert.Equal((Department.Lights, "The left lamp flickers", new("Check the left lamp", TaskItemStatus.ToDo)), (note.Department, note.Text, note.Task));

        // Without its task, it can have another.
        var made = Assert.Single(await g.Admin.Read<List<TaskResponse>>($"{g.ProductionUrl}/tasks"));
        await g.Ok(g.Admin.DeleteAsync($"{g.ProductionUrl}/tasks/{made.Id}"));
        Assert.Null((await g.Report()).Notes.Single().Task);
        await g.Ok(g.Admin.PostAsJsonAsync(task, Group.Task("Again")));

        // The task stays when the note, or the whole event, goes.
        await g.Ok(g.Admin.DeleteAsync(g.EventUrl));
        Assert.Equal("Again", Assert.Single(await g.Admin.Read<List<TaskResponse>>($"{g.ProductionUrl}/tasks")).Title);
    }

    [Fact]
    public async Task Merging_and_leaving_keep_attendance()
    {
        var g = await NewGroup(startsInHours: 2);
        await g.Ok(g.Put(callTimes: [new(g.Ravi, -180)]));
        var twin = await g.AddPerson("Ravi K");
        await g.Ok(g.Put(calls: [g.Asha, g.Ravi, twin]));
        await g.Ok(g.Attend(twin, Attendance.Late, 7));
        await g.Ok(g.Admin.PostAsJsonAsync($"/api/orgs/{g.Id}/contacts/{g.Ravi}/merge", new { duplicateId = twin }));
        Assert.Contains(("Ravi", Attendance.Late, 7), await g.People());

        // The event starts later, but they were there.
        foreach (var entry in (await g.Admin.Read<ProductionDetailResponse>(g.ProductionUrl)).Team.Where(t => t.ContactId != null))
            await g.Ok(g.Admin.DeleteAsync($"{g.ProductionUrl}/team/{entry.Id}"));
        Assert.Equal([("Ravi", Attendance.Late, 7)], await g.People());
    }

    private async Task<Group> NewGroup(double startsInHours = -2)
    {
        var admin = await factory.NewUser("Admin");
        var id = await admin.CreateOrganization();
        var production = (await (await admin.PostAsJsonAsync($"/api/orgs/{id}/productions",
            new { title = "Hamlet", description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null }))
            .Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        var group = new Group(admin, id, production, DateTime.UtcNow.AddHours(5.5 + startsInHours)); // India's clock.
        await group.SetUp();
        return group;
    }

    private class Group(HttpClient admin, Guid id, Guid production, DateTime startsAt)
    {
        private Guid scheduled;

        public HttpClient Admin => admin;
        public Guid Id => id;
        public Guid Asha { get; private set; }
        public Guid Ravi { get; private set; }
        public string ProductionUrl => $"/api/orgs/{id}/productions/{production}";
        public string EventUrl => $"/api/orgs/{id}/events/{scheduled}";

        public async Task SetUp()
        {
            Asha = await AddPerson("Asha");
            Ravi = await AddPerson("Ravi");
            var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/events", Body(0, [Asha, Ravi], null));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            scheduled = (await response.Content.ReadFromJsonAsync<EventResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task<Guid> AddPerson(string name)
        {
            var contact = await admin.CreateContact(id, name);
            await Ok(admin.PostAsJsonAsync($"{ProductionUrl}/team", new { contactId = contact, department = "Cast", jobTitle = (string?)null }));
            return contact;
        }

        private object Body(double hoursLater, Guid[]? contactIds, IReadOnlyList<CallTimeRequest>? callTimes) => new
        {
            productionId = production,
            type = "Rehearsal",
            title = (string?)null,
            startsAt = $"{startsAt.AddHours(hoursLater):yyyy-MM-ddTHH:mm}:00",
            endsAt = $"{startsAt.AddHours(hoursLater + 3):yyyy-MM-ddTHH:mm}:00",
            venueId = (Guid?)null,
            note = (string?)null,
            contactIds,
            callTimes,
        };

        public static object Task(string title) =>
            new { title, department = "Lights", contactId = (Guid?)null, dueOn = (string?)null, note = (string?)null };

        public Task<HttpResponseMessage> Put(double hoursLater = 0, Guid[]? calls = null, IReadOnlyList<CallTimeRequest>? callTimes = null) =>
            admin.PutAsJsonAsync(EventUrl, Body(hoursLater, calls, callTimes));

        public Task<HttpResponseMessage> Attend(Guid contact, Attendance? attendance, int? minutesLate = null, HttpClient? client = null) =>
            (client ?? admin).PutAsJsonAsync($"{EventUrl}/calls/{contact}/attendance", new AttendanceRequest(attendance, minutesLate), OrganizationHelpers.Json);

        public Task<HttpResponseMessage> Save(ReportDetails from, ReportDetails to, HttpClient? client = null) =>
            (client ?? admin).PutAsJsonAsync($"{EventUrl}/report", new ReportChangeRequest(from, to), OrganizationHelpers.Json);

        public Task<HttpResponseMessage> AddNote(string text, HttpClient? client = null) =>
            (client ?? admin).PostAsJsonAsync($"{EventUrl}/report/notes", new { department = "Props", text });

        public Task<EventReportResponse> Report() => admin.Read<EventReportResponse>($"{EventUrl}/report");

        public async Task<EventResponse> Event() => (await admin.Read<EventCallSheetResponse>($"{EventUrl}/call-sheet")).Event;

        public async Task<List<(string, Attendance?, int?)>> People() =>
            (await Report()).People.Select(p => (p.Name, p.Attendance, p.MinutesLate)).ToList();

        public async Task Ok(Task<HttpResponseMessage> answer)
        {
            var response = await answer;
            Assert.True(response.StatusCode == HttpStatusCode.NoContent, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }
    }
}
