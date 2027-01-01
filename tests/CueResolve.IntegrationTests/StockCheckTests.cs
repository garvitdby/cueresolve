using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Activity;
using CueResolve.Api.Inventory;
using CueResolve.Api.Productions;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Inventory;
using CueResolve.Domain.Organizations;

namespace CueResolve.IntegrationTests;

public class StockCheckTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData(OrganizationRole.StageManager, true, true)]
    [InlineData(OrganizationRole.Crew, true, false)]
    [InlineData(OrganizationRole.Cast, false, false)]
    [InlineData(OrganizationRole.BoxOffice, false, false)]
    public async Task Crew_count_and_managers_decide(OrganizationRole role, bool canCount, bool canDecide)
    {
        var g = await Group.Create(factory);
        var member = await factory.Join(g.Admin, g.Id, role);
        HttpStatusCode When(bool allowed, HttpStatusCode then) => allowed ? then : HttpStatusCode.Forbidden;

        Assert.Equal(When(canCount, HttpStatusCode.NoContent), (await g.PostStart(member, null)).StatusCode);
        var check = canCount ? (await g.Checks()).Single().Id : await g.Start();
        Assert.Equal(When(canCount, HttpStatusCode.OK), (await member.GetAsync($"{g.Url}/{check}")).StatusCode);
        Assert.Equal(When(canCount, HttpStatusCode.OK), (await member.GetAsync(g.Url)).StatusCode);
        Assert.Equal(When(canCount, HttpStatusCode.OK), (await g.PutCount(member, check, g.Chair, 11)).StatusCode);
        if (!canCount) await g.PutCount(g.Admin, check, g.Chair, 11);

        // Nothing changes before a manager accepts it.
        Assert.Equal(12, (await g.Item(g.Chair)).Count);
        Assert.Equal(When(canDecide, HttpStatusCode.OK), (await g.Accept(member, check)).StatusCode);
        Assert.Equal(canDecide ? 11 : 12, (await g.Item(g.Chair)).Count);
        Assert.Equal(When(canDecide, HttpStatusCode.NoContent), (await member.DeleteAsync($"{g.Url}/{check}")).StatusCode);
    }

    [Fact]
    public async Task What_is_lent_is_not_missing_and_lending_goes_on()
    {
        var g = await Group.Create(factory);
        await g.Lend(g.Chair, 4);
        var check = await g.Start();
        var counted = await g.Count(check, g.Chair, 8);
        Assert.Equal((8, 8, null), (counted.Expected, counted.Found, counted.Change));

        // One is missing, and then three more go out.
        Assert.Equal(new StockChange(g.Chair, 11, ItemCondition.Good), (await g.Count(check, g.Chair, 7, before: 8)).Change);
        await g.Lend(g.Chair, 3);
        Assert.False(Assert.Single((await g.Read(check)).Counts).IsOutdated);
        Assert.Equal(HttpStatusCode.OK, (await g.Accept(g.Admin, check)).StatusCode);
        var item = await g.Item(g.Chair);
        Assert.Equal((11, 7), (item.Count, item.Out));
    }

    [Fact]
    public async Task A_count_is_worthless_once_the_item_was_changed()
    {
        var g = await Group.Create(factory);
        var check = await g.Start();
        await g.Count(check, g.Chair, 10);
        await g.Count(check, g.Lamp, 5);
        // The manager corrects it by hand, and accepting must not take off two more.
        var details = new ItemDetails("Chair", ItemCategory.Furniture, 12, null, ItemCondition.Good, "Store", null);
        await g.Admin.PutAsJsonAsync($"{g.Items}/{g.Chair}", new ItemChangeRequest(details, details with { Count = 10 }), OrganizationHelpers.Json);

        var counts = (await g.Read(check)).Counts;
        Assert.Equal([(true, true), (false, false)], counts.Select(c => (c.IsOutdated, c.Change is null)));
        Assert.Equal(HttpStatusCode.OK, (await g.Accept(g.Admin, check)).StatusCode);
        Assert.Equal((10, 5), ((await g.Item(g.Chair)).Count, (await g.Item(g.Lamp)).Count));
        Assert.Equal("Lamp", Assert.Single((await g.Read(check)).Counts).ItemName);
    }

    [Fact]
    public async Task More_lent_than_was_found_means_counting_again()
    {
        var g = await Group.Create(factory);
        var check = await g.Start();
        await g.Count(check, g.Chair, 2);
        await g.Lend(g.Chair, 5);
        Assert.True(Assert.Single((await g.Read(check)).Counts).IsOutdated);
    }

    [Fact]
    public async Task Two_people_do_not_overwrite_each_other()
    {
        var g = await Group.Create(factory);
        var check = await g.Start();
        await g.Count(check, g.Chair, 10);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PutCount(g.Admin, check, g.Chair, 11)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await g.PutCount(g.Admin, check, g.Chair, 10)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await g.PutCount(g.Admin, check, g.Chair, 11, before: 10)).StatusCode);

        // Nor does a manager accept what they have not seen.
        var seen = await g.Changes(check);
        await g.Count(check, g.Lamp, 1);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Accept(g.Admin, check, seen)).StatusCode);
        Assert.Equal(12, (await g.Item(g.Chair)).Count);
    }

    [Fact]
    public async Task A_count_against_something_else_than_the_page_showed_is_refused()
    {
        var g = await Group.Create(factory);
        var check = await g.Start();
        var shown = new ShownItem(12, 0, ItemCondition.Good);
        // Counted while all were here, and then three go out before it is saved.
        await g.Lend(g.Chair, 3);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PutCount(g.Admin, check, g.Chair, 12, shown: shown)).StatusCode);
        // A condition the page did not show yet must not be undone.
        var worn = shown with { Out = 3, Condition = ItemCondition.Worn };
        Assert.Equal(HttpStatusCode.Conflict, (await g.PutCount(g.Admin, check, g.Chair, 9, shown: worn)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await g.PutCount(g.Admin, check, g.Chair, 9, shown: shown with { Out = 3 })).StatusCode);
    }

    [Fact]
    public async Task The_same_number_does_not_hide_a_note_or_a_condition()
    {
        var g = await Group.Create(factory);
        var check = await g.Start();
        Assert.Equal(HttpStatusCode.OK, (await g.PutCount(g.Admin, check, g.Chair, 10, ItemCondition.NeedsRepair, note: "Broken legs")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PutCount(g.Admin, check, g.Chair, 10)).StatusCode);
        Assert.Equal("Broken legs", Assert.Single((await g.Read(check)).Counts).Note);
    }

    [Fact]
    public async Task Accepting_says_which_reservations_are_short()
    {
        var g = await Group.Create(factory);
        var hamlet = await g.CreateProduction("Hamlet");
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);
        await g.Admin.PostAsJsonAsync(
            $"{g.Items}/{g.Chair}/reservations", new ReserveRequest(Guid.NewGuid(), 12, hamlet, day, day, []), OrganizationHelpers.Json);
        var check = await g.Start();
        await g.Count(check, g.Chair, 8);
        await g.Count(check, g.Lamp, 2);
        var changes = await g.Changes(check);
        // Also when the first answer was lost.
        for (var i = 0; i < 2; i++)
        {
            var response = await g.Accept(g.Admin, check, changes);
            var accepted = (await response.Content.ReadFromJsonAsync<StockCheckAcceptedResponse>(OrganizationHelpers.Json))!;
            var item = Assert.Single(accepted.ShortItems);
            Assert.Equal(("Chair", "Hamlet"), (item.ItemName, Assert.Single(item.Reservations).Production));
        }
    }

    [Fact]
    public async Task A_place_is_checked_on_its_own()
    {
        var g = await Group.Create(factory);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostStart(g.Admin, "Nowhere")).StatusCode);
        var check = await g.Start("store");
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostStart(g.Admin, "Store")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.PostStart(g.Admin, null)).StatusCode);
        // The same request again, as after a lost answer.
        Assert.Equal(HttpStatusCode.NoContent, (await g.PostStart(g.Admin, "store", check)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostStart(g.Admin, "Trunk", check)).StatusCode);
        Assert.Equal(2, (await g.Checks()).Count);

        Assert.Equal(HttpStatusCode.OK, (await g.PutCount(g.Admin, check, g.Chair, 12)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PutCount(g.Admin, check, g.Lamp, 1)).StatusCode);
        foreach (var wrong in new[] { -1, 10_000 }) Assert.Equal(HttpStatusCode.BadRequest, (await g.PutCount(g.Admin, check, g.Chair, wrong)).StatusCode);
    }

    [Fact]
    public async Task Conditions_are_taken_over_and_nothing_left_retires_the_item()
    {
        var g = await Group.Create(factory);
        var check = await g.Start();
        await g.Count(check, g.Chair, 12, ItemCondition.Worn);
        await g.Count(check, g.Lamp, 0);
        var accepted = await g.Changes(check);
        Assert.Equal(HttpStatusCode.OK, (await g.Accept(g.Admin, check)).StatusCode);
        Assert.Equal((12, ItemCondition.Worn), ((await g.Item(g.Chair)).Count, (await g.Item(g.Chair)).Condition));
        Assert.Equal((0, true), ((await g.Item(g.Lamp)).Count, (await g.Item(g.Lamp)).IsRetired));

        // Finished, it can be read but not changed, and accepting twice does nothing.
        var finished = await g.Read(check);
        Assert.NotNull(finished.Check.FinishedOn);
        Assert.All(finished.Counts, c => Assert.Equal((false, null), (c.IsOutdated, c.Change)));
        Assert.Equal(HttpStatusCode.Conflict, (await g.PutCount(g.Admin, check, g.Chair, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await g.Accept(g.Admin, check, accepted)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Accept(g.Admin, check, [])).StatusCode);

        var log = (await g.Admin.Read<ActivityPageResponse>($"/api/orgs/{g.Id}/activity")).Entries;
        Assert.Single(log, e => e is { Action: ActivityAction.StockCheckAccepted, Count: 2 });
    }

    [Fact]
    public async Task Only_the_latest_finished_ones_are_kept()
    {
        var g = await Group.Create(factory);
        var first = await g.Start();
        await g.Accept(g.Admin, first);
        for (var i = 0; i < StockCheckEndpoints.FinishedKept; i++) await g.Accept(g.Admin, await g.Start());
        var checks = await g.Checks();
        Assert.Equal(StockCheckEndpoints.FinishedKept, checks.Count);
        Assert.DoesNotContain(checks, c => c.Id == first);
    }

    /// <summary>An organization with twelve chairs in the store and three lamps in a trunk.</summary>
    private sealed record Group(HttpClient Admin, Guid Id, Guid Chair, Guid Lamp)
    {
        public string Items => $"/api/orgs/{Id}/inventory";
        public string Url => $"{Items}/stock-checks";

        public static async Task<Group> Create(ApiFactory factory)
        {
            var admin = await factory.NewUser("Asha");
            var id = await admin.CreateOrganization();
            async Task<Guid> Add(string name, int count, string place)
            {
                var details = new ItemDetails(name, ItemCategory.Furniture, count, null, ItemCondition.Good, place, null);
                var response = await admin.PostAsJsonAsync($"/api/orgs/{id}/inventory", details, OrganizationHelpers.Json);
                return (await response.Content.ReadFromJsonAsync<ItemResponse>(OrganizationHelpers.Json))!.Id;
            }
            return new(admin, id, await Add("Chair", 12, "Store"), await Add("Lamp", 3, "Trunk"));
        }

        public Task<HttpResponseMessage> PostStart(HttpClient client, string? place, Guid? id = null) =>
            client.PostAsJsonAsync(Url, new StartStockCheckRequest(id ?? Guid.NewGuid(), place));

        public async Task<Guid> Start(string? place = null)
        {
            var id = Guid.NewGuid();
            Assert.Equal(HttpStatusCode.NoContent, (await PostStart(Admin, place, id)).StatusCode);
            return id;
        }

        public async Task<HttpResponseMessage> PutCount(
            HttpClient client, Guid check, Guid item, int found, ItemCondition condition = ItemCondition.Good, int? before = null,
            ShownItem? shown = null, string? note = null)
        {
            var now = await Item(item);
            return await client.PutAsJsonAsync(
                $"{Url}/{check}/items/{item}",
                new CountItemRequest(
                    found, condition, note, shown ?? new(now.Count, now.Out, now.Condition),
                    before is { } count ? new(count, ItemCondition.Good, null) : null),
                OrganizationHelpers.Json);
        }

        public async Task<StockCountResponse> Count(
            Guid check, Guid item, int found, ItemCondition condition = ItemCondition.Good, int? before = null)
        {
            var response = await PutCount(Admin, check, item, found, condition, before);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<StockCountResponse>(OrganizationHelpers.Json))!;
        }

        public Task<List<StockCheckResponse>> Checks() => Admin.Read<List<StockCheckResponse>>(Url);
        public Task<StockCheckDetailResponse> Read(Guid check) => Admin.Read<StockCheckDetailResponse>($"{Url}/{check}");
        public async Task<StockChange[]> Changes(Guid check) => [.. (await Read(check)).Counts.Select(c => c.Change).OfType<StockChange>()];

        public async Task<HttpResponseMessage> Accept(HttpClient client, Guid check, StockChange[]? changes = null) =>
            await client.PostAsJsonAsync(
                $"{Url}/{check}/accept", new AcceptStockCheckRequest(changes ?? await Changes(check)), OrganizationHelpers.Json);

        public async Task<ItemResponse> Item(Guid item) => (await Admin.Read<List<ItemResponse>>(Items)).Single(i => i.Id == item);

        public async Task<Guid> CreateProduction(string title)
        {
            var response = await Admin.PostAsJsonAsync(
                $"/api/orgs/{Id}/productions",
                new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public async Task Lend(Guid item, int count)
        {
            var contact = await Admin.CreateContact(Id, "Ravi");
            var response = await Admin.PostAsJsonAsync(
                $"{Items}/{item}/loans", new LendRequest(Guid.NewGuid(), count, null, contact, null, null, null, []), OrganizationHelpers.Json);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
