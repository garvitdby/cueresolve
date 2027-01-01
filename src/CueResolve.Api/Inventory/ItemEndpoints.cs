using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Inventory;
using CueResolve.Infrastructure.Persistence;
using static CueResolve.Api.StaleEdits;

namespace CueResolve.Api.Inventory;

/// <param name="Out">How many of them are lent.</param>
/// <param name="PhotoId">Null without a photo.</param>
public record ItemResponse(
    Guid Id, string Code, string Name, ItemCategory Category, int Count, string? Size, ItemCondition Condition, string? Place,
    string? Note, bool IsRetired, int Out, Guid? PhotoId);

public record ItemDetails(
    [Required] string Name, ItemCategory Category, int Count, string? Size, ItemCondition Condition, string? Place, string? Note)
{
    public ItemDetails Clean() => this with
    {
        Name = ContactDetails.CleanName(Name),
        Size = Blank(ContactDetails.CleanName(Size)),
        Place = Blank(ContactDetails.CleanName(Place)),
        Note = ContactDetails.CleanNote(Note),
    };

    /// <summary>For details that were cleaned.</summary>
    public Dictionary<string, string[]> Errors()
    {
        var errors = new Dictionary<string, string[]>();
        if (Name.Length is 0 or > InventoryItem.NameMaxLength)
            errors["name"] = [$"Enter a name of up to {InventoryItem.NameMaxLength} characters."];
        if (Count is < 1 or > InventoryItem.MaxCount) errors["count"] = [$"Enter a count from 1 to {InventoryItem.MaxCount}."];
        if (Size?.Length > InventoryItem.SizeMaxLength) errors["size"] = [$"Use up to {InventoryItem.SizeMaxLength} characters for the size."];
        if (Place?.Length > InventoryItem.PlaceMaxLength)
            errors["place"] = [$"Use up to {InventoryItem.PlaceMaxLength} characters for the storage place."];
        if (Note?.Length > InventoryItem.NoteMaxLength) errors["note"] = [$"Use up to {InventoryItem.NoteMaxLength} characters for the note."];
        return errors;
    }

    private static string? Blank(string text) => text.Length == 0 ? null : text;
}

/// <summary>Only what differs between the two is changed, and refused when it is no longer as in the first.</summary>
public record ItemChangeRequest(ItemDetails From, ItemDetails To);

public record RetireItemRequest(bool IsRetired);

public static class ItemEndpoints
{
    public const int MaxItems = 2000;

    public static void MapInventoryEndpoints(this IEndpointRouteBuilder organization)
    {
        var items = organization.MapGroup("/inventory");
        items.MapGet("", List).WithName("ListItems");

        var managed = items.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageInventory);
        managed.MapPost("", Create).WithName("CreateItem").ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{itemId:guid}", Update).WithName("UpdateItem")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{itemId:guid}/retirement", Retire).WithName("RetireItem")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{itemId:guid}", Delete).WithName("DeleteItem")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        items.MapItemPhotoEndpoints(managed);
        items.MapLendingEndpoints(managed);
        items.MapStockCheckEndpoints(managed);
        managed.MapItemImportEndpoints();
    }

    private static Task<List<ItemResponse>> List(AppDbContext db, CancellationToken ct) =>
        (from item in db.InventoryItems
         orderby item.Name, item.Id
         select new ItemResponse(
             item.Id, item.Code, item.Name, item.Category, item.Count, item.Size, item.Condition, item.Place, item.Note, item.IsRetired,
             db.ItemLoans.Where(l => l.ItemId == item.Id && l.ClosedAt == null).Sum(l => l.Count),
             db.ItemPhotos.Where(p => p.ItemId == item.Id).Select(p => (Guid?)p.Id).FirstOrDefault())).ToListAsync(ct);

    private static async Task<Results<Created<ItemResponse>, ValidationProblem, ProblemHttpResult>> Create(
        ItemDetails request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var details = request.Clean();
        if (details.Errors() is { Count: > 0 } errors) return TypedResults.ValidationProblem(errors);

        ItemResponse? created = null;
        await db.InTransaction(async () =>
        {
            created = null;
            await db.LockOrganization(ct);
            var codes = await Codes(db, ct);
            if (codes.Count >= MaxItems) return false;
            var item = New(details, codes, DateTimeOffset.UtcNow);
            db.Add(item);
            await db.RecordOncePerHour(user.UserId(), ActivityAction.InventoryChanged, null, ct);
            await db.SaveChangesAsync(ct);
            created = new ItemResponse(
                item.Id, item.Code, item.Name, item.Category, item.Count, item.Size, item.Condition, item.Place, item.Note, false, 0, null);
            return true;
        }, ct);
        return created is null ? TooMany() : TypedResults.Created((string?)null, created);
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Update(
        Guid itemId, ItemChangeRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (from, to) = (request.From.Clean(), request.To.Clean());
        if (to.Errors() is { Count: > 0 } errors) return TypedResults.ValidationProblem(errors);

        var problem = await Change(db, itemId, async item =>
        {
            if (IsStale(from.Name, to.Name, item.Name) || IsStale(from.Category, to.Category, item.Category)
                || IsStale(from.Count, to.Count, item.Count) || IsStale(from.Size, to.Size, item.Size)
                || IsStale(from.Condition, to.Condition, item.Condition) || IsStale(from.Place, to.Place, item.Place)
                || IsStale(from.Note, to.Note, item.Note)) return Stale();
            if (to.Count != from.Count && await LendingEndpoints.Out(db, itemId, ct) is var lent && to.Count < lent)
                return TypedResults.Problem($"{lent} {(lent == 1 ? "is" : "are")} out, so there cannot be fewer than that.", statusCode: 409);
            if (to.Name != from.Name) item.Name = to.Name;
            if (to.Category != from.Category) item.Category = to.Category;
            if (to.Count != from.Count) item.Count = to.Count;
            if (to.Size != from.Size) item.Size = to.Size;
            if (to.Condition != from.Condition) item.Condition = to.Condition;
            if (to.Place != from.Place) item.Place = to.Place;
            if (to.Note != from.Note) item.Note = to.Note;
            if (db.ChangeTracker.HasChanges()) await db.RecordOncePerHour(user.UserId(), ActivityAction.InventoryChanged, null, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Retire(
        Guid itemId, RetireItemRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await Change(db, itemId, async item =>
        {
            if (item.IsRetired == request.IsRetired) return null;
            if (request.IsRetired && await LendingEndpoints.CheckUnused(db, itemId, ct) is { } used) return used;
            if (!request.IsRetired && item.Count == 0)
                return TypedResults.Problem("None are left. Edit the item and enter how many there are now.", statusCode: 409);
            db.Record(user.UserId(), request.IsRetired ? ActivityAction.ItemRetired : ActivityAction.ItemRestored, item.Name);
            item.IsRetired = request.IsRetired;
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Delete(
        Guid itemId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await Change(db, itemId, async item =>
        {
            if (await db.ItemLoans.AnyAsync(l => l.ItemId == itemId, ct))
                return TypedResults.Problem("This item has been lent, so its history is kept. Retire it instead.", statusCode: 409);
            db.Remove(item); // Its photo and reservations go with it.
            db.Record(user.UserId(), ActivityAction.ItemDeleted, item.Name);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <param name="work">Gets the item under the organization's lock. What it changes is saved unless it gives a problem.</param>
    internal static async Task<ProblemHttpResult?> Change(
        AppDbContext db, Guid itemId, Func<InventoryItem, Task<ProblemHttpResult?>> work, CancellationToken ct)
    {
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var item = await db.InventoryItems.SingleOrDefaultAsync(i => i.Id == itemId, ct);
            problem = item is null ? TypedResults.Problem("This item no longer exists.", statusCode: 404) : await work(item);
            if (problem is not null) return false;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem;
    }

    /// <summary>One for every item, so their number is the number of items.</summary>
    internal static Task<HashSet<string>> Codes(AppDbContext db, CancellationToken ct) => db.InventoryItems.Select(i => i.Code).ToHashSetAsync(ct);

    internal static InventoryItem New(ItemDetails details, HashSet<string> codes, DateTimeOffset now) => new()
    {
        Code = InventoryItem.NewCode(codes),
        Name = details.Name,
        Category = details.Category,
        Count = details.Count,
        Size = details.Size,
        Condition = details.Condition,
        Place = details.Place,
        Note = details.Note,
        CreatedAt = now,
    };

    internal static ProblemHttpResult TooMany() =>
        TypedResults.Problem($"An organization can have up to {MaxItems} items, retired ones included.", statusCode: 409);
}
