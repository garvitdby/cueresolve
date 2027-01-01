using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Activity;
using CueResolve.Api.Inventory;
using CueResolve.Api.Productions;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Inventory;
using CueResolve.Domain.Organizations;

namespace CueResolve.IntegrationTests;

public class LendingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // Organizations use Indian time, and a test that runs around midnight still gets the right day.
    private static DateOnly Day(int fromToday) => DateOnly.FromDateTime(DateTimeOffset.UtcNow.AddHours(5.5).DateTime).AddDays(fromToday);

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true, true)]
    [InlineData(OrganizationRole.StageManager, true, true)]
    [InlineData(OrganizationRole.Crew, true, false)]
    [InlineData(OrganizationRole.Cast, false, false)]
    [InlineData(OrganizationRole.BoxOffice, false, false)]
    public async Task Crew_lend_managers_reserve_and_the_rest_see_only_until_when(OrganizationRole role, bool canLend, bool canReserve)
    {
        var g = await Group.Create(factory);
        var loan = await g.Lend(g.Admin, 2, contact: g.Ravi, due: Day(3), note: "In the red box");
        var member = await factory.Join(g.Admin, g.Id, role);

        var seen = Assert.Single((await g.Lending(member)).Out);
        Assert.Equal((2, Day(3), false), (seen.Count, seen.DueOn, seen.IsOverdue));
        Assert.Equal(canLend ? ("Ravi", "Hamlet", "In the red box") : (null, null, null), (seen.Person, seen.Production, seen.Note));
        Assert.Equal(canLend ? ItemCondition.Good : null, seen.Condition);

        Assert.Equal(canLend ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await member.GetAsync($"{g.Items}/loans")).StatusCode);
        Assert.Equal(canLend ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await g.PostLoan(member, 1)).StatusCode);
        Assert.Equal(canLend ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await g.TakeBack(member, loan, 2, 2)).StatusCode);
        Assert.Equal(canLend ? 1 : 0, (await g.Lending(member)).Past.Count);

        Assert.Equal(canReserve ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await g.PostReservation(member, 1, 1, 2)).StatusCode);
        await g.Reserve(1, 1, 2);
        var reservation = (await g.Lending(member)).Reservations[0];
        Assert.Equal("Hamlet", reservation.Production);
        Assert.Equal(canReserve ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden,
            (await member.DeleteAsync($"{g.Item}/reservations/{reservation.Id}")).StatusCode);
    }

    [Fact]
    public async Task Crew_lend_only_to_the_team()
    {
        var g = await Group.Create(factory);
        var crew = await factory.Join(g.Admin, g.Id, OrganizationRole.Crew);
        var meera = await g.Admin.CreateContact(g.Id, "Meera");

        // They choose someone by their place in the team, without learning which contact that is.
        var ravi = Assert.Single((await crew.Read<ProductionDetailResponse>($"/api/orgs/{g.Id}/productions/{g.Hamlet}")).Team);
        Assert.Null(ravi.ContactId);
        Assert.Equal(HttpStatusCode.OK, (await g.PostLoan(crew, 1, entry: ravi.Id)).StatusCode);
        Assert.Equal("Ravi", Assert.Single((await g.Lending(crew)).Out).Person);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(crew, 1, production: await g.Production("Macbeth"), entry: ravi.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(crew, 1, contact: g.Ravi)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(crew, 1, contact: meera)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(crew, 1, production: (Guid?)null, contact: g.Ravi)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await g.PostLoan(g.Admin, 1, production: (Guid?)null, contact: meera)).StatusCode);

        // Nor does anyone reach into another organization.
        var other = await Group.Create(factory);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(g.Admin, 1, production: other.Hamlet)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(g.Admin, 1, contact: other.Ravi)).StatusCode);
    }

    [Fact]
    public async Task Nothing_is_lent_twice()
    {
        var g = await Group.Create(factory);
        foreach (var wrong in new[] { await g.PostLoan(g.Admin, 0), await g.PostLoan(g.Admin, 1, production: (Guid?)null), await g.PostLoan(g.Admin, 1, due: Day(-1)), await g.PostLoan(g.Admin, 1, note: new('x', 501)) })
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(g.Admin, 13)).StatusCode);

        // The same request again, as after a lost answer.
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await g.PostLoan(g.Admin, 11, id: id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await g.PostLoan(g.Admin, 11, id: id)).StatusCode);
        Assert.Equal(11, (await g.ReadItem()).Out);
        // Changed since, it must not look saved.
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(g.Admin, 10, id: id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(g.Admin, 11, due: Day(2), id: id)).StatusCode);

        // Two people at once, with one piece left.
        var both = await Task.WhenAll(g.PostLoan(g.Admin, 1), g.PostLoan(g.Admin, 1));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], both.Select(r => r.StatusCode).Order());
        Assert.Equal(12, (await g.ReadItem()).Out);
    }

    [Fact]
    public async Task Some_come_back_and_lost_ones_lower_the_count()
    {
        var g = await Group.Create(factory);
        var loan = await g.Lend(g.Admin, 5);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.TakeBack(g.Admin, loan, 5, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.TakeBack(g.Admin, loan, 5, 4, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await g.TakeBack(g.Admin, loan, 5, int.MaxValue, int.MaxValue)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await g.TakeBack(g.Admin, loan, 5, 2, 1, ItemCondition.Worn, "One fell")).StatusCode);
        var item = await g.ReadItem();
        Assert.Equal((11, 2, ItemCondition.Good), (item.Count, item.Out, item.Condition));
        // Sent again, or by someone who still sees five.
        Assert.Equal(HttpStatusCode.Conflict, (await g.TakeBack(g.Admin, loan, 5, 2)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await g.TakeBack(g.Admin, loan, 2, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.TakeBack(g.Admin, loan, 2, 2)).StatusCode);
        var lending = await g.Lending(g.Admin);
        Assert.Empty(lending.Out);
        Assert.Equal([(1, true, "One fell"), (2, false, "One fell"), (2, false, null)],
            lending.Past.Select(p => (p.Count, p.IsLost, p.NoteBack)).OrderBy(p => p.NoteBack is null).ThenBy(p => p.Count));
    }

    [Fact]
    public async Task The_last_lost_piece_retires_the_item_and_one_piece_keeps_its_condition()
    {
        var g = await Group.Create(factory, count: 1);
        var loan = await g.Lend(g.Admin, 1);
        await g.TakeBack(g.Admin, loan, 1, 1, 0, ItemCondition.NeedsRepair);
        Assert.Equal(ItemCondition.NeedsRepair, (await g.ReadItem()).Condition);

        loan = await g.Lend(g.Admin, 1);
        await g.TakeBack(g.Admin, loan, 1, 0, 1);
        var item = await g.ReadItem();
        Assert.Equal((0, true), (item.Count, item.IsRetired));
        Assert.Equal(HttpStatusCode.Conflict, (await g.Retire(false)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostLoan(g.Admin, 1)).StatusCode);

        var details = new ItemDetails(item.Name, item.Category, 0, null, item.Condition, null, null);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Change(details, details with { Count = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Retire(false)).StatusCode);
    }

    [Fact]
    public async Task Too_many_reservations_warn_and_can_be_saved_anyway()
    {
        var g = await Group.Create(factory);
        var macbeth = await g.Production("Macbeth");
        foreach (var wrong in new[] { await g.PostReservation(g.Admin, 0, 1, 2), await g.PostReservation(g.Admin, 1, 2, 1), await g.PostReservation(g.Admin, 1, -2, -1) })
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostReservation(g.Admin, 13, 1, 2)).StatusCode);

        Assert.Empty(await Conflicts(await g.PostReservation(g.Admin, 8, 1, 5)));
        Assert.Empty(await Conflicts(await g.PostReservation(g.Admin, 12, 6, 9, macbeth)));

        var conflict = Assert.Single(await Conflicts(await g.PostReservation(g.Admin, 5, 4, 5, macbeth)));
        Assert.Equal((false, 8, "Hamlet", Day(1), (DateOnly?)Day(5)), (conflict.IsLoan, conflict.Count, conflict.Production, conflict.From, conflict.To));
        Assert.Equal(2, (await g.Lending(g.Admin)).Reservations.Count);

        // Accepting one does not cover another that nobody saw.
        Assert.Equal(2, (await Conflicts(await g.PostReservation(g.Admin, 5, 4, 6, macbeth, [conflict.Id]))).Count);
        Assert.Empty(await Conflicts(await g.PostReservation(g.Admin, 5, 4, 5, macbeth, [conflict.Id])));
        Assert.Equal(3, (await g.Lending(g.Admin)).Reservations.Count);
    }

    [Fact]
    public async Task Lending_what_others_reserved_warns_but_not_the_production_itself()
    {
        var g = await Group.Create(factory);
        var macbeth = await g.Production("Macbeth");
        await g.Reserve(10, 2, 4);

        Assert.Empty(await Conflicts(await g.PostLoan(g.Admin, 3, production: macbeth, due: Day(1))));
        var conflict = Assert.Single(await Conflicts(await g.PostLoan(g.Admin, 3, production: macbeth, due: Day(2))));
        Assert.Equal("Hamlet", conflict.Production);
        Assert.Equal(3, (await g.ReadItem()).Out);
        Assert.Empty(await Conflicts(await g.PostLoan(g.Admin, 9, due: Day(4))));

        // And the other way round: what is out without a due date cannot be counted on.
        var h = await Group.Create(factory);
        await h.Lend(h.Admin, 12, contact: h.Ravi);
        var lent = Assert.Single(await Conflicts(await h.PostReservation(h.Admin, 1, 100, 101, await h.Production("Macbeth"))));
        Assert.Equal((true, "Ravi", null), (lent.IsLoan, lent.Person, lent.To));
    }

    [Fact]
    public async Task Losing_pieces_says_which_reservations_are_short()
    {
        var g = await Group.Create(factory, count: 1);
        var loan = await g.Lend(g.Admin, 1, due: Day(1));
        await g.Reserve(1, 5, 6);
        Assert.False(Assert.Single((await g.Lending(g.Admin)).Reservations).IsShort);

        var response = await g.TakeBack(g.Admin, loan, 1, 0, 1);
        var taken = (await response.Content.ReadFromJsonAsync<TakenBackResponse>(OrganizationHelpers.Json))!;
        Assert.Equal(("Hamlet", true), (Assert.Single(taken.ShortReservations).Production, taken.ShortReservations[0].IsShort));
        Assert.True(Assert.Single((await g.Lending(g.Admin)).Reservations).IsShort);
    }

    [Fact]
    public async Task Taking_back_does_not_undo_a_condition_entered_meanwhile()
    {
        var g = await Group.Create(factory, count: 1);
        var loan = await g.Lend(g.Admin, 1);
        var details = new ItemDetails("Chair", ItemCategory.Furniture, 1, null, ItemCondition.Good, "Store", null);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Change(details, details with { Condition = ItemCondition.NeedsRepair })).StatusCode);
        await g.TakeBack(g.Admin, loan, 1, 1);
        Assert.Equal(ItemCondition.NeedsRepair, (await g.ReadItem()).Condition);
    }

    [Fact]
    public async Task A_cancelled_production_needs_nothing()
    {
        var g = await Group.Create(factory);
        await g.Reserve(12, 1, 5);
        var request = new { title = "Hamlet", description = (string?)null, status = "Cancelled", opensOn = (string?)null, closesOn = (string?)null };
        Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.PutAsJsonAsync($"/api/orgs/{g.Id}/productions/{g.Hamlet}", request)).StatusCode);

        Assert.Empty((await g.Lending(g.Admin)).Reservations);
        Assert.Equal(HttpStatusCode.Conflict, (await g.PostReservation(g.Admin, 1, 1, 2)).StatusCode);
        Assert.Empty(await Conflicts(await g.PostLoan(g.Admin, 12, production: (Guid?)null, contact: g.Ravi, due: Day(3))));
        var loan = Assert.Single((await g.Lending(g.Admin)).Out).Id;
        await g.TakeBack(g.Admin, loan, 12, 12);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Retire(true)).StatusCode);
    }

    [Fact]
    public async Task What_is_out_comes_with_the_first_due_first()
    {
        var g = await Group.Create(factory);
        foreach (int? due in new int?[] { null, 9, 0 }) await g.Lend(g.Admin, 1, due: due is { } day ? Day(day) : null);
        var list = await g.Admin.Read<List<OutNowResponse>>($"{g.Items}/loans");
        Assert.Equal([Day(0), Day(9), null], list.Select(l => l.Loan.DueOn));
        Assert.All(list, l => Assert.Equal(("Chair", "Store"), (l.ItemName, l.Place)));
        Assert.All(list, l => Assert.False(l.Loan.IsOverdue));
    }

    [Fact]
    public async Task What_is_out_keeps_its_item_its_borrower_and_its_production()
    {
        var g = await Group.Create(factory);
        var loan = await g.Lend(g.Admin, 3, contact: g.Ravi);
        var details = new ItemDetails("Chair", ItemCategory.Furniture, 12, null, ItemCondition.Good, "Store", null);

        Assert.Equal(HttpStatusCode.Conflict, (await g.Change(details, details with { Count = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Change(details, details with { Count = 3 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Retire(true)).StatusCode);
        foreach (var url in new[] { g.Item, $"/api/orgs/{g.Id}/contacts/{g.Ravi}", $"/api/orgs/{g.Id}/productions/{g.Hamlet}" })
        {
            var refused = await g.Admin.DeleteAsync(url);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            if (url != g.Item) Assert.Contains("Chair", await refused.Content.ReadAsStringAsync());
        }

        // A merge takes the loan along.
        var kept = await g.Admin.CreateContact(g.Id, "Ravi Kumar");
        Assert.Equal(HttpStatusCode.NoContent, await g.Admin.Merge(g.Id, kept, g.Ravi));
        Assert.Equal("Ravi Kumar", Assert.Single((await g.Lending(g.Admin)).Out).Person);

        await g.TakeBack(g.Admin, loan, 3, 3);
        await g.Reserve(1, 0, 1);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Retire(true)).StatusCode);
        foreach (var url in new[] { $"/api/orgs/{g.Id}/contacts/{kept}", $"/api/orgs/{g.Id}/productions/{g.Hamlet}" })
            Assert.Equal(HttpStatusCode.NoContent, (await g.Admin.DeleteAsync(url)).StatusCode);
        var lending = await g.Lending(g.Admin);
        Assert.Equal((null, null, 3), (lending.Past.Single().Person, lending.Past.Single().Production, lending.Past.Single().Count));
        Assert.Empty(lending.Reservations);
        Assert.Equal(HttpStatusCode.Conflict, (await g.Admin.DeleteAsync(g.Item)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await g.Retire(true)).StatusCode);
    }

    [Fact]
    public async Task The_log_says_little_and_never_who_has_it()
    {
        var g = await Group.Create(factory);
        for (var i = 0; i < 3; i++) await g.TakeBack(g.Admin, await g.Lend(g.Admin, 1, contact: g.Ravi), 1, 1);
        await g.TakeBack(g.Admin, await g.Lend(g.Admin, 2), 2, 0, 2);
        await g.Reserve(1, 1, 2);

        var log = (await g.Admin.Read<ActivityPageResponse>($"/api/orgs/{g.Id}/activity")).Entries;
        Assert.Single(log, e => e.Action == ActivityAction.ItemsLent && e.Subject is null);
        Assert.Single(log, e => e.Action == ActivityAction.ItemsTakenBack && e.Subject is null);
        Assert.Single(log, e => e.Action == ActivityAction.ItemsWrittenOff && e is { Subject: "Chair", Count: 2 });
        Assert.Single(log, e => e.Action == ActivityAction.ReservationsChanged && e.ProductionTitle == "Hamlet");
    }

    private static async Task<IReadOnlyList<ClaimResponse>> Conflicts(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ClaimResultResponse>(OrganizationHelpers.Json))!.Conflicts;
    }

    /// <summary>An organization with twelve chairs, and Ravi in the team of Hamlet.</summary>
    private sealed record Group(HttpClient Admin, Guid Id, Guid ItemId, Guid Hamlet, Guid Ravi)
    {
        public string Items => $"/api/orgs/{Id}/inventory";
        public string Item => $"{Items}/{ItemId}";

        public static async Task<Group> Create(ApiFactory factory, int count = 12)
        {
            var admin = await factory.NewUser("Asha");
            var id = await admin.CreateOrganization();
            var ravi = await admin.CreateContact(id, "Ravi");
            var details = new ItemDetails("Chair", ItemCategory.Furniture, count, null, ItemCondition.Good, "Store", null);
            var added = await admin.PostAsJsonAsync($"/api/orgs/{id}/inventory", details, OrganizationHelpers.Json);
            var item = (await added.Content.ReadFromJsonAsync<ItemResponse>(OrganizationHelpers.Json))!.Id;
            var group = new Group(admin, id, item, Guid.Empty, ravi);
            group = group with { Hamlet = await group.Production("Hamlet") };
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync(
                $"/api/orgs/{id}/productions/{group.Hamlet}/team", new { contactId = ravi, department = "Props", jobTitle = (string?)null })).StatusCode);
            return group;
        }

        public async Task<Guid> Production(string title)
        {
            var response = await Admin.PostAsJsonAsync($"/api/orgs/{Id}/productions", new { title, description = (string?)null, status = "Planning", opensOn = (string?)null, closesOn = (string?)null });
            return (await response.Content.ReadFromJsonAsync<ProductionResponse>(OrganizationHelpers.Json))!.Id;
        }

        public Task<ItemLendingResponse> Lending(HttpClient client) => client.Read<ItemLendingResponse>($"{Item}/lending");

        public async Task<ItemResponse> ReadItem() => (await Admin.Read<List<ItemResponse>>(Items)).Single(i => i.Id == ItemId);

        /// <param name="production">Hamlet when left out, and nobody's when null.</param>
        public Task<HttpResponseMessage> PostLoan(
            HttpClient client, int count, Optional production = default, Guid? contact = null, DateOnly? due = null, string? note = null, Guid? id = null,
            Guid? entry = null) =>
            client.PostAsJsonAsync($"{Item}/loans", new LendRequest(
                id ?? Guid.NewGuid(), count, production.Or(Hamlet), contact, entry, due, note, []), OrganizationHelpers.Json);

        public async Task<Guid> Lend(HttpClient client, int count, Guid? contact = null, DateOnly? due = null, string? note = null)
        {
            var id = Guid.NewGuid();
            Assert.Empty(await Conflicts(await PostLoan(client, count, contact: contact, due: due, note: note, id: id)));
            return id;
        }

        public Task<HttpResponseMessage> TakeBack(
            HttpClient client, Guid loan, int isOut, int back, int lost = 0, ItemCondition condition = ItemCondition.Good, string? note = null) =>
            client.PostAsJsonAsync($"{Item}/loans/{loan}/return", new TakeBackRequest(isOut, back, lost, condition, note), OrganizationHelpers.Json);

        public Task<HttpResponseMessage> PostReservation(
            HttpClient client, int count, int from, int to, Guid? production = null, Guid[]? accepted = null) =>
            client.PostAsJsonAsync($"{Item}/reservations", new ReserveRequest(
                Guid.NewGuid(), count, production ?? Hamlet, Day(from), Day(to), accepted ?? []), OrganizationHelpers.Json);

        public async Task Reserve(int count, int from, int to) => Assert.Empty(await Conflicts(await PostReservation(Admin, count, from, to)));

        public Task<HttpResponseMessage> Retire(bool isRetired) => Admin.PutAsJsonAsync($"{Item}/retirement", new { isRetired });

        public Task<HttpResponseMessage> Change(ItemDetails from, ItemDetails to) =>
            Admin.PutAsJsonAsync(Item, new ItemChangeRequest(from, to), OrganizationHelpers.Json);
    }

    /// <summary>Tells a value that is null from one that was left out.</summary>
    private readonly struct Optional
    {
        private readonly bool _isSet;
        private readonly Guid? _value;
        private Optional(Guid? value) => (_isSet, _value) = (true, value);
        public Guid? Or(Guid fallback) => _isSet ? _value : fallback;
        public static implicit operator Optional(Guid? value) => new(value);
        public static implicit operator Optional(Guid value) => new(value);
    }
}
