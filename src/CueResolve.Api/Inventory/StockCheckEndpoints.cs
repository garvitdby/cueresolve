using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Inventory;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Inventory;

/// <param name="Place">Null for everything.</param>
/// <param name="FinishedOn">Null while people are counting.</param>
/// <param name="Counted">How many items were counted.</param>
public record StockCheckResponse(Guid Id, string? Place, DateOnly StartedOn, DateOnly? FinishedOn, int Counted);

/// <param name="Expected">How many should have been there when it was counted.</param>
/// <param name="IsOutdated">Whether the item was changed since, so that it has to be counted again.</param>
/// <param name="Change">What accepting would change. Null for nothing.</param>
public record StockCountResponse(
    Guid ItemId, string ItemName, int Expected, int Found, ItemCondition Condition, string? Note, bool IsOutdated, StockChange? Change);

/// <param name="Count">The item's new count, also when only the condition changes.</param>
public record StockChange(Guid ItemId, int Count, ItemCondition Condition);

public record StockCheckDetailResponse(StockCheckResponse Check, IReadOnlyList<StockCountResponse> Counts);

/// <param name="Id">Chosen by the page, so that trying again after a lost answer does not start two.</param>
public record StartStockCheckRequest(Guid Id, string? Place);

/// <param name="Item">The item as the page showed it, because that is what the person counted against.</param>
/// <param name="Before">The count the page showed for the item, or null when it was not counted yet.</param>
public record CountItemRequest(int Found, ItemCondition Condition, string? Note, ShownItem Item, ShownCount? Before);

public record ShownItem(int Count, int Out, ItemCondition Condition);

public record ShownCount(int Found, ItemCondition Condition, string? Note);

/// <param name="Changes">Every change the page showed. Refused when the result is different now.</param>
public record AcceptStockCheckRequest(IReadOnlyList<StockChange> Changes);

/// <param name="ShortItems">Items with fewer pieces now than are reserved.</param>
public record StockCheckAcceptedResponse(IReadOnlyList<ShortItemResponse> ShortItems);

public static class StockCheckEndpoints
{
    public const int MaxOpen = 10;
    public const int FinishedKept = 10;

    public static void MapStockCheckEndpoints(this IEndpointRouteBuilder items, IEndpointRouteBuilder managed)
    {
        var checks = items.MapGroup("/stock-checks").RequireAuthorization(OrganizationPolicies.LendItems);
        checks.MapGet("", List).WithName("ListStockChecks");
        checks.MapGet("/{checkId:guid}", Get).WithName("GetStockCheck");
        checks.MapPost("", Start).WithName("StartStockCheck").ProducesProblem(StatusCodes.Status409Conflict);
        checks.MapPut("/{checkId:guid}/items/{itemId:guid}", CountItem).WithName("CountItem")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        var decided = managed.MapGroup("/stock-checks/{checkId:guid}");
        decided.MapPost("/accept", Accept).WithName("AcceptStockCheck")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        decided.MapDelete("", Delete).WithName("DeleteStockCheck");
    }

    /// <summary>Those still going on first, then the newest.</summary>
    private static async Task<List<StockCheckResponse>> List(AppDbContext db, CancellationToken ct)
    {
        var zone = await EventEndpoints.Zone(db, ct);
        var checks = await db.StockChecks.AsNoTracking().OrderBy(c => c.FinishedAt != null).ThenByDescending(c => c.StartedAt)
            .Select(c => new { Check = c, Counted = db.StockCounts.Count(n => n.CheckId == c.Id) }).ToListAsync(ct);
        return checks.ConvertAll(c => Response(c.Check, c.Counted, zone));
    }

    private static async Task<Results<Ok<StockCheckDetailResponse>, NotFound>> Get(Guid checkId, AppDbContext db, CancellationToken ct)
    {
        var check = await db.StockChecks.AsNoTracking().SingleOrDefaultAsync(c => c.Id == checkId, ct);
        if (check is null) return TypedResults.NotFound();
        var counts = (await Counted(db, checkId, ct)).ConvertAll(c => Response(c, check.FinishedAt is not null));
        return TypedResults.Ok(new StockCheckDetailResponse(Response(check, counts.Count, await EventEndpoints.Zone(db, ct)), counts));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Start(
        StartStockCheckRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var place = ContactDetails.CleanName(request.Place);
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var check = new StockCheck { Id = request.Id, Place = place.Length == 0 ? null : place, StartedAt = DateTimeOffset.UtcNow };
            if (await db.StockChecks.AsNoTracking().SingleOrDefaultAsync(c => c.Id == request.Id, ct) is { } saved)
            {
                if (saved.Place != check.Place) problem = Refuse($"A stock check of {saved.Place ?? "everything"} was started already. Look at the list again.");
                return false;
            }
            var open = await db.StockChecks.Where(c => c.FinishedAt == null).Select(c => c.Place).ToListAsync(ct);
            if (open.Exists(p => string.Equals(p, check.Place, StringComparison.OrdinalIgnoreCase)))
                problem = Refuse("This is already being checked. Open that stock check and go on with it.");
            else if (open.Count >= MaxOpen)
                problem = Refuse($"There can be up to {MaxOpen} stock checks at a time. Finish one first.");
            else if (!(await db.InventoryItems.AsNoTracking().ToListAsync(ct)).Exists(check.Covers))
                problem = Refuse("There are no items to check.");
            if (problem is not null) return false;

            db.Add(check);
            db.Record(user.UserId(), ActivityAction.StockCheckStarted, check.Place);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<Ok<StockCountResponse>, ValidationProblem, ProblemHttpResult>> CountItem(
        Guid checkId, Guid itemId, CountItemRequest request, AppDbContext db, CancellationToken ct)
    {
        var note = ContactDetails.CleanNote(request.Note);
        var errors = new Dictionary<string, string[]>();
        if (request.Found is < 0 or > InventoryItem.MaxCount) errors["found"] = [$"Enter a count from 0 to {InventoryItem.MaxCount}."];
        if (note?.Length > StockCount.NoteMaxLength) errors["note"] = [$"Use up to {StockCount.NoteMaxLength} characters for the note."];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        StockCountResponse? saved = null;
        var problem = await ItemEndpoints.Change(db, itemId, async item =>
        {
            var check = await db.StockChecks.SingleOrDefaultAsync(c => c.Id == checkId, ct);
            if (check is null) return Gone();
            if (check.FinishedAt is not null) return Refuse("This stock check is finished. Start a new one to count again.");
            if (!check.Covers(item))
                return Refuse(item.IsRetired ? "This item is retired, so it is not counted." : "This item is kept somewhere else, so it is not part of this stock check.");

            var count = await db.StockCounts.SingleOrDefaultAsync(c => c.CheckId == checkId && c.ItemId == itemId, ct);
            var saving = new ShownCount(request.Found, request.Condition, note);
            if (count is not null && Shown(count) != request.Before && Shown(count) != saving)
                return Refuse($"Someone else has counted this meanwhile and found {count.Found}. Look at it again.");
            var isOut = await LendingEndpoints.Out(db, itemId, ct);
            if (request.Item != new ShownItem(item.Count, isOut, item.Condition))
                return Refuse("This item was changed, lent or taken back meanwhile. Check how many are here, then save again.");
            if (request.Found + isOut > InventoryItem.MaxCount) return Refuse($"An item can have up to {InventoryItem.MaxCount} pieces.");

            if (count is null) db.Add(count = new StockCount { CheckId = checkId, ItemId = itemId });
            (count.Found, count.Condition, count.Note) = (request.Found, request.Condition, note);
            (count.CountThen, count.OutThen, count.ConditionThen) = (item.Count, isOut, item.Condition);
            saved = Response(new CountedItem(count, item, isOut), false);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(saved) : problem;
    }

    private static async Task<Results<Ok<StockCheckAcceptedResponse>, ProblemHttpResult>> Accept(
        Guid checkId, AcceptStockCheckRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var check = await db.StockChecks.SingleOrDefaultAsync(c => c.Id == checkId, ct);
            if (check is null)
            {
                problem = Gone();
                return false;
            }

            var counts = await Counted(db, checkId, ct);
            if (check.FinishedAt is not null)
            {
                var accepted = counts.Where(c => c.Count.IsTakenOver).Select(c => new StockChange(c.Item.Id, c.Count.NewCount, c.Count.Condition));
                if (!accepted.ToHashSet().SetEquals(request.Changes))
                    problem = Refuse("Someone has accepted a different result meanwhile. Look at it again.");
                return false;
            }
            var changes = counts.Select(c => Response(c, false).Change).OfType<StockChange>().ToHashSet();
            if (!changes.SetEquals(request.Changes)) problem = Refuse("The result has changed meanwhile. Look at it again, then accept it.");
            if (problem is not null) return false;

            foreach (var change in changes)
            {
                var item = await db.InventoryItems.SingleAsync(i => i.Id == change.ItemId, ct);
                (item.Count, item.Condition) = (change.Count, change.Condition);
                if (item.Count == 0) item.IsRetired = true;
                var count = await db.StockCounts.SingleAsync(c => c.CheckId == checkId && c.ItemId == change.ItemId, ct);
                (count.Condition, count.IsTakenOver) = (change.Condition, true);
            }
            // These were not taken over, so the finished check must not look as if they were.
            var outdated = counts.Where(c => c.IsOutdated).Select(c => c.Count.Id).ToList();
            await db.StockCounts.Where(c => outdated.Contains(c.Id)).ExecuteDeleteAsync(ct);
            check.FinishedAt = DateTimeOffset.UtcNow;
            db.Record(user.UserId(), ActivityAction.StockCheckAccepted, check.Place, count: changes.Count);
            await db.SaveChangesAsync(ct);
            var old = await db.StockChecks.Where(c => c.FinishedAt != null).OrderByDescending(c => c.FinishedAt).Skip(FinishedKept)
                .Select(c => c.Id).ToListAsync(ct);
            await db.StockChecks.Where(c => old.Contains(c.Id)).ExecuteDeleteAsync(ct);
            return true;
        }, ct);
        if (problem is not null) return problem;
        var fewer = await db.StockCounts.Where(c => c.CheckId == checkId && c.IsTakenOver && c.Found + c.OutThen < c.CountThen)
            .Select(c => c.ItemId).ToListAsync(ct);
        return TypedResults.Ok(new StockCheckAcceptedResponse(await LendingEndpoints.Short(db, fewer, ct)));
    }

    private static async Task<Results<NoContent, NotFound>> Delete(Guid checkId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var deleted = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var check = await db.StockChecks.SingleOrDefaultAsync(c => c.Id == checkId, ct);
            if (check is null) return false;
            db.Remove(check); // What was counted goes with it.
            db.Record(user.UserId(), ActivityAction.StockCheckDeleted, check.Place);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static ShownCount Shown(StockCount count) => new(count.Found, count.Condition, count.Note);

    private record CountedItem(StockCount Count, InventoryItem Item, int OutNow)
    {
        public bool IsOutdated => Count.IsOutdated(Item, OutNow);
    }

    private static Task<List<CountedItem>> Counted(AppDbContext db, Guid checkId, CancellationToken ct) => (
        from count in db.StockCounts
        where count.CheckId == checkId
        join item in db.InventoryItems on count.ItemId equals item.Id
        orderby item.Name, item.Id
        select new CountedItem(count, item, db.ItemLoans.Where(l => l.ItemId == item.Id && l.ClosedAt == null).Sum(l => l.Count)))
        .AsNoTracking().ToListAsync(ct);

    /// <param name="isFinished">The result is part of the inventory then, so it can neither change anything nor become outdated.</param>
    private static StockCountResponse Response(CountedItem counted, bool isFinished)
    {
        var (count, item, _) = counted;
        var isOutdated = !isFinished && counted.IsOutdated;
        // Left alone, the condition must not undo what someone entered for the item since.
        var condition = count.Condition == count.ConditionThen ? item.Condition : count.Condition;
        var changes = !isFinished && !isOutdated && (count.NewCount != item.Count || condition != item.Condition);
        return new(
            item.Id, item.Name, count.Expected, count.Found, count.Condition, count.Note, isOutdated,
            changes ? new StockChange(item.Id, count.NewCount, condition) : null);
    }

    private static StockCheckResponse Response(StockCheck check, int counted, TimeZoneInfo zone) => new(
        check.Id, check.Place, LendingEndpoints.Day(check.StartedAt, zone),
        check.FinishedAt is { } finished ? LendingEndpoints.Day(finished, zone) : null, counted);

    private static ProblemHttpResult Gone() => TypedResults.Problem("This stock check no longer exists.", statusCode: 404);

    private static ProblemHttpResult Refuse(string reason) => TypedResults.Problem(reason, statusCode: 409);
}
