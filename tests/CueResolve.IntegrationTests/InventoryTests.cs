using System.Net;
using System.Net.Http.Json;
using CueResolve.Api.Activity;
using CueResolve.Api.Contacts;
using CueResolve.Api.Inventory;
using CueResolve.Api.Security;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Inventory;
using CueResolve.Domain.Organizations;

namespace CueResolve.IntegrationTests;

public class InventoryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly ItemDetails Lamp = new("Brass  lamp ", ItemCategory.Prop, 2, null, ItemCondition.Good, "Green trunk", " ");
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 0xFF, 0xD9];

    [Theory]
    [InlineData(OrganizationRole.ProductionManager, true)]
    [InlineData(OrganizationRole.StageManager, true)]
    [InlineData(OrganizationRole.Crew, false)]
    [InlineData(OrganizationRole.Cast, false)]
    [InlineData(OrganizationRole.BoxOffice, false)]
    public async Task Everyone_looks_and_managers_edit(OrganizationRole role, bool canEdit)
    {
        var (admin, url, id) = await Group();
        var item = await Add(admin, url, Lamp);
        var photo = await SetPhoto(admin, url, item.Id, Jpeg);
        var member = await factory.Join(admin, id, role);

        Assert.Equal("Brass lamp", Assert.Single(await Items(member, url)).Name);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"{url}/photos/{photo}/thumbnail")).StatusCode);

        var refused = new[]
        {
            await member.PostAsJsonAsync(url, Lamp, OrganizationHelpers.Json),
            await Change(member, url, item.Id, Lamp, Lamp with { Count = 3 }),
            await member.PutAsJsonAsync($"{url}/{item.Id}/retirement", new { isRetired = false }),
            await member.PutAsJsonAsync($"{url}/{item.Id}/photo", new { image = Jpeg, thumbnail = Jpeg }),
            await member.PostAsJsonAsync($"{url}/import/preview", new { csv = "Name\nX" }),
            await member.PostAsJsonAsync($"{url}/import", new { csv = "Name\nX" }),
            await member.DeleteAsync($"{url}/{item.Id}/photo"),
            await member.DeleteAsync($"{url}/{item.Id}"),
        };
        Assert.All(refused, r => Assert.Equal(canEdit, r.StatusCode != HttpStatusCode.Forbidden));
        Assert.All(refused, r => Assert.True(r.IsSuccessStatusCode || !canEdit));
    }

    [Fact]
    public async Task Items_are_cleaned_and_checked()
    {
        var (admin, url, _) = await Group();
        var item = await Add(admin, url, Lamp);
        Assert.Equal(("Brass lamp", 2, null, InventoryItem.CodeLength), (item.Name, item.Count, item.Note, item.Code.Length));
        foreach (var wrong in new[] { Lamp with { Name = " " }, Lamp with { Count = 0 }, Lamp with { Count = 10_000 }, Lamp with { Place = new('x', 101) } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(url, wrong, OrganizationHelpers.Json)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Change(admin, url, item.Id, Lamp, wrong)).StatusCode);
        }
    }

    [Fact]
    public async Task Two_people_do_not_undo_each_other()
    {
        var (admin, url, _) = await Group();
        var item = await Add(admin, url, Lamp);

        Assert.Equal(HttpStatusCode.NoContent, (await Change(admin, url, item.Id, Lamp, Lamp with { Count = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Change(admin, url, item.Id, Lamp, Lamp with { Place = "Shelf" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Change(admin, url, item.Id, Lamp, Lamp with { Count = 7 })).StatusCode);

        var now = Assert.Single(await Items(admin, url));
        Assert.Equal((5, "Shelf", item.Code), (now.Count, now.Place, now.Code));
    }

    [Fact]
    public async Task Retired_items_stay_and_deleted_ones_go_with_their_photo()
    {
        var (admin, url, id) = await Group();
        var item = await Add(admin, url, Lamp);
        var photo = await SetPhoto(admin, url, item.Id, Jpeg);
        await admin.PutAsJsonAsync($"{url}/{item.Id}/retirement", new { isRetired = true });
        Assert.True(Assert.Single(await Items(admin, url)).IsRetired);
        await admin.PutAsJsonAsync($"{url}/{item.Id}/retirement", new { isRetired = false });
        Assert.False(Assert.Single(await Items(admin, url)).IsRetired);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{url}/{item.Id}")).StatusCode);
        Assert.Empty(await Items(admin, url));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{url}/photos/{photo}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{url}/{item.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Change(admin, url, item.Id, Lamp, Lamp)).StatusCode);
    }

    [Fact]
    public async Task A_photo_is_a_small_jpeg_that_only_members_see()
    {
        var (admin, url, _) = await Group();
        var item = await Add(admin, url, Lamp);
        Task<HttpResponseMessage> Put(byte[] image, byte[] thumbnail) => admin.PutAsJsonAsync($"{url}/{item.Id}/photo", new { image, thumbnail });

        var large = new byte[ItemPhoto.ThumbnailMaxBytes + 1];
        Jpeg.AsSpan(0, 4).CopyTo(large);
        Jpeg.AsSpan(7).CopyTo(large.AsSpan(large.Length - 2));
        Assert.Equal(HttpStatusCode.BadRequest, (await Put("<svg></svg>"u8.ToArray(), Jpeg)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(Jpeg, [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(Jpeg, large)).StatusCode);

        var first = await SetPhoto(admin, url, item.Id, large);
        var second = await SetPhoto(admin, url, item.Id, Jpeg);
        Assert.Equal(second, Assert.Single(await Items(admin, url)).PhotoId);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{url}/photos/{first}")).StatusCode);

        var response = await admin.GetAsync($"{url}/photos/{second}");
        Assert.Equal(Jpeg, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());

        // Neither through their organization's address nor through one of their own.
        var (stranger, theirs, _) = await Group();
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync($"{url}/photos/{second}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"{theirs}/photos/{second}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{url}/{item.Id}/photo")).StatusCode);
        Assert.Null(Assert.Single(await Items(admin, url)).PhotoId);
    }

    [Fact]
    public async Task Spreadsheets_are_explained_and_imported_once()
    {
        var (admin, url, id) = await Group();
        await Add(admin, url, Lamp);
        const string csv = """
            सामान,Type,Qty,Size,हालत,Location,Remarks,Price
            पीतल का दीया,प्रॉप,१२,,अच्छी,Box 3,From Asha,400
            brass lamp,Props,1,,,GREEN TRUNK,,
            Brass lamp,Props,4.0,Large,Needs repair,Green trunk,,
            Crown,Jewellery,,,shiny,,,
            crown,Prop,2,,,,,
            Sword,Prop,several,,,,,
            ,Prop,1,,,,,
            Chair,Furniture,0,,,,,
            """;
        var response = await admin.PostAsJsonAsync($"{url}/import/preview", new { csv });
        var preview = (await response.Content.ReadFromJsonAsync<ImportItemsPreviewResponse>(OrganizationHelpers.Json))!;
        Assert.Equal(["Price"], preview.IgnoredColumns);
        Assert.Equal(
            [
                ImportRowStatus.New, ImportRowStatus.Skipped, ImportRowStatus.New, ImportRowStatus.New, ImportRowStatus.Skipped,
                ImportRowStatus.Problem, ImportRowStatus.Problem, ImportRowStatus.Problem,
            ],
            preview.Rows.Select(r => r.Status));
        Assert.Equal(new ItemDetails("पीतल का दीया", ItemCategory.Prop, 12, null, ItemCondition.Good, "Box 3", "From Asha"), preview.Rows[0].Details);
        Assert.Equal((4, ItemCondition.NeedsRepair), (preview.Rows[2].Details.Count, preview.Rows[2].Details.Condition));
        Assert.Contains("Jewellery", preview.Rows[3].Reason);
        Assert.Contains("shiny", preview.Rows[3].Reason);
        Assert.Single(await Items(admin, url));

        foreach (var expected in new[] { 3, 0 })
        {
            var saved = await admin.PostAsJsonAsync($"{url}/import", new { csv });
            Assert.Equal(expected, (await saved.Content.ReadFromJsonAsync<ImportResponse>(OrganizationHelpers.Json))!.Imported);
        }
        var items = await Items(admin, url);
        Assert.Equal(4, items.Select(i => i.Code).Distinct().Count());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{url}/import", new { csv = "Qty\n3" })).StatusCode);
    }

    [Fact]
    public async Task Serial_numbers_are_not_counts()
    {
        var (admin, url, _) = await Group();
        await admin.PostAsJsonAsync($"{url}/import", new { csv = "Number,Name,Qty\n7,Lamp,2" });
        Assert.Equal(2, Assert.Single(await Items(admin, url)).Count);
    }

    [Fact]
    public async Task Looking_at_many_photos_does_not_block_the_rest()
    {
        var (admin, url, _) = await Group();
        for (var i = 0; i < RateLimits.AllPerMinute + 20; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{url}/photos/{Guid.Empty}/thumbnail")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Size_is_limited_and_the_log_stays_short()
    {
        var (admin, url, id) = await Group();
        Task<HttpResponseMessage> Import(int from) =>
            admin.PostAsJsonAsync($"{url}/import", new { csv = "Name\n" + string.Join('\n', Enumerable.Range(from, 1000).Select(i => $"Item {i}")) });
        Assert.Equal(HttpStatusCode.OK, (await Import(0)).StatusCode);
        await Add(admin, url, Lamp);
        await Add(admin, url, Lamp);
        Assert.Equal(HttpStatusCode.Conflict, (await Import(1000)).StatusCode);

        var log = await admin.Read<ActivityPageResponse>($"/api/orgs/{id}/activity");
        Assert.Equal((1, 1), (log.Entries.Count(e => e.Action == ActivityAction.InventoryChanged), log.Entries.Count(e => e.Action == ActivityAction.ItemsImported)));
    }

    private async Task<(HttpClient Admin, string Url, Guid Id)> Group()
    {
        var admin = await factory.NewUser("Asha");
        var id = await admin.CreateOrganization();
        return (admin, $"/api/orgs/{id}/inventory", id);
    }

    private static Task<List<ItemResponse>> Items(HttpClient client, string url) => client.Read<List<ItemResponse>>(url);

    private static async Task<ItemResponse> Add(HttpClient client, string url, ItemDetails details)
    {
        var response = await client.PostAsJsonAsync(url, details, OrganizationHelpers.Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ItemResponse>(OrganizationHelpers.Json))!;
    }

    private static Task<HttpResponseMessage> Change(HttpClient client, string url, Guid item, ItemDetails from, ItemDetails to) =>
        client.PutAsJsonAsync($"{url}/{item}", new ItemChangeRequest(from, to), OrganizationHelpers.Json);

    private static async Task<Guid> SetPhoto(HttpClient client, string url, Guid item, byte[] image)
    {
        var response = await client.PutAsJsonAsync($"{url}/{item}/photo", new { image, thumbnail = Jpeg });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ItemPhotoResponse>(OrganizationHelpers.Json))!.PhotoId;
    }
}
