using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Inventory;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;
using Claim = CueResolve.Domain.Inventory.Claim;

namespace CueResolve.Api.Inventory;

/// <summary>Who has it, its condition and the note are null for members who cannot lend.</summary>
public record LoanResponse(
    Guid Id, int Count, DateOnly LentOn, DateOnly? DueOn, bool IsOverdue, string? Production, string? Person, ItemCondition? Condition,
    string? Note);

/// <param name="Condition">Null when it was lost.</param>
public record PastLoanResponse(
    Guid Id, int Count, DateOnly LentOn, DateOnly ClosedOn, bool IsLost, string? Production, string? Person, ItemCondition? Condition,
    string? NoteOut, string? NoteBack);

/// <param name="IsShort">Whether there are not enough pieces for everything on one of these days.</param>
public record ReservationResponse(Guid Id, int Count, string Production, DateOnly FromDay, DateOnly ToDay, bool IsShort);

/// <param name="Past">The newest first, and only for those who can lend.</param>
/// <param name="Reservations">Those that are not over, for productions that are not either.</param>
public record ItemLendingResponse(
    IReadOnlyList<LoanResponse> Out, IReadOnlyList<PastLoanResponse> Past, IReadOnlyList<ReservationResponse> Reservations);

public record OutNowResponse(Guid ItemId, string ItemName, string ItemCode, string? Place, LoanResponse Loan);

/// <param name="To">Null for a loan without a due date.</param>
public record ClaimResponse(Guid Id, bool IsLoan, int Count, string? Production, string? Person, DateOnly From, DateOnly? To);

/// <param name="Conflicts">What needs the same pieces on those days. Empty when it was saved.</param>
public record ClaimResultResponse(IReadOnlyList<ClaimResponse> Conflicts);

/// <param name="Id">Chosen by the page, so that trying again after a lost answer does not lend twice.</param>
/// <param name="ContactId">The person, chosen by someone who sees the contacts.</param>
/// <param name="TeamEntryId">The person by their place in the production's team, for crew, who never get the ids of contacts.</param>
/// <param name="AcceptedConflicts">The conflicts the person has seen and wants to go ahead with.</param>
public record LendRequest(
    Guid Id, int Count, Guid? ProductionId, Guid? ContactId, Guid? TeamEntryId, DateOnly? DueOn, string? Note, IReadOnlyList<Guid> AcceptedConflicts);

/// <param name="Out">How many were out when the page was loaded.</param>
/// <param name="Lost">Lost or broken. They are taken off the item's count.</param>
public record TakeBackRequest(int Out, int Back, int Lost, ItemCondition Condition, string? Note);

/// <param name="ShortReservations">After something was lost: reservations there are not enough pieces for.</param>
public record TakenBackResponse(IReadOnlyList<ReservationResponse> ShortReservations);

public record ShortItemResponse(Guid ItemId, string ItemName, IReadOnlyList<ReservationResponse> Reservations);

/// <param name="Id">Chosen by the page, as for lending.</param>
public record ReserveRequest(
    Guid Id, int Count, Guid ProductionId, DateOnly FromDay, DateOnly ToDay, IReadOnlyList<Guid> AcceptedConflicts);

public static class LendingEndpoints
{
    public const int MaxPast = 20;
    public const int MaxReservations = 50;

    public static void MapLendingEndpoints(this IEndpointRouteBuilder items, IEndpointRouteBuilder managed)
    {
        items.MapGet("/{itemId:guid}/lending", Get).WithName("GetItemLending");

        var lending = items.MapGroup("").RequireAuthorization(OrganizationPolicies.LendItems);
        lending.MapGet("/loans", ListOut).WithName("ListItemsOut");
        lending.MapPost("/{itemId:guid}/loans", Lend).WithName("LendItem")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        lending.MapPost("/{itemId:guid}/loans/{loanId:guid}/return", TakeBack).WithName("TakeItemBack")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        managed.MapPost("/{itemId:guid}/reservations", Reserve).WithName("ReserveItem")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{itemId:guid}/reservations/{reservationId:guid}", RemoveReservation).WithName("RemoveItemReservation")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Results<Ok<ItemLendingResponse>, NotFound>> Get(
        Guid itemId, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!await db.InventoryItems.AnyAsync(i => i.Id == itemId, ct)) return TypedResults.NotFound();
        var canLend = tenant.Role?.CanLendItems() == true;
        var zone = await EventEndpoints.Zone(db, ct);
        var today = Day(DateTimeOffset.UtcNow, zone);

        var loans = db.ItemLoans.Where(l => l.ItemId == itemId);
        var isOut = await Named(db, loans.Where(l => l.ClosedAt == null).OrderBy(l => l.DueOn == null).ThenBy(l => l.DueOn).ThenBy(l => l.LentAt))
            .ToListAsync(ct);
        var past = canLend
            ? await Named(db, loans.Where(l => l.ClosedAt != null).OrderByDescending(l => l.ClosedAt).ThenBy(l => l.Id).Take(MaxPast)).ToListAsync(ct)
            : [];

        return TypedResults.Ok(new ItemLendingResponse(
            isOut.ConvertAll(l => Response(l, canLend, today, zone)),
            past.ConvertAll(l => new PastLoanResponse(
                l.Loan.Id, l.Loan.Count, Day(l.Loan.LentAt, zone), Day(l.Loan.ClosedAt!.Value, zone), l.Loan.IsLost, l.Production, l.Person,
                l.Loan.ConditionBack, l.Loan.NoteOut, l.Loan.NoteBack)),
            await Reservations(db, itemId, today, ct)));
    }

    /// <summary>What is due first comes first, so overdue things are at the top.</summary>
    private static async Task<List<OutNowResponse>> ListOut(AppDbContext db, CancellationToken ct)
    {
        var zone = await EventEndpoints.Zone(db, ct);
        var today = Day(DateTimeOffset.UtcNow, zone);
        var loans = await Named(db, db.ItemLoans.Where(l => l.ClosedAt == null)).ToListAsync(ct);
        var items = await db.InventoryItems.Where(i => db.ItemLoans.Any(l => l.ItemId == i.Id && l.ClosedAt == null))
            .Select(i => new { i.Id, i.Name, i.Code, i.Place }).ToDictionaryAsync(i => i.Id, ct);
        return [.. from l in loans
                   where items.ContainsKey(l.Loan.ItemId)
                   let item = items[l.Loan.ItemId]
                   orderby l.Loan.DueOn is null, l.Loan.DueOn, item.Name, l.Loan.LentAt
                   select new OutNowResponse(item.Id, item.Name, item.Code, item.Place, Response(l, true, today, zone))];
    }

    private static async Task<Results<Ok<ClaimResultResponse>, ValidationProblem, ProblemHttpResult>> Lend(
        Guid itemId, LendRequest request, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var today = Day(DateTimeOffset.UtcNow, await EventEndpoints.Zone(db, ct));
        var note = ContactDetails.CleanNote(request.Note);
        var errors = new Dictionary<string, string[]>();
        if (request.Count < 1) errors["count"] = ["Enter how many go out."];
        if (request.DueOn < today) errors["dueOn"] = ["The due date cannot be in the past."];
        if (request.ProductionId is null && request.ContactId is null) errors["productionId"] = ["Choose a production or a person."];
        CheckNote(note, errors);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        IReadOnlyList<ClaimResponse> conflicts = [];
        var problem = await ItemEndpoints.Change(db, itemId, async item =>
        {
            conflicts = [];
            var (refused, contact) = await FindPerson(db, tenant, request, ct);
            if (await db.ItemLoans.SingleOrDefaultAsync(l => l.Id == request.Id, ct) is { } saved)
            {
                return refused is null
                    && (saved.ItemId, saved.Count, saved.ProductionId, saved.ContactId, saved.DueOn, saved.NoteOut)
                        == (itemId, request.Count, request.ProductionId, contact, request.DueOn, note)
                    ? null
                    : AlreadySaved();
            }
            if (item.IsRetired) return Refuse("This item is retired. Bring it back into use first.");
            if (request.ProductionId is { } production && !await db.Productions.AnyAsync(p => p.Id == production, ct))
                return Refuse("This production no longer exists.");
            if (refused is not null) return refused;

            var here = item.Count - await Out(db, itemId, ct);
            if (request.Count > here) return Refuse(here == 0 ? "None are here any more." : $"Only {here} {(here == 1 ? "is" : "are")} here.");
            var wanted = new Claim(request.Id, request.ProductionId, true, request.Count, today, request.DueOn);
            conflicts = await Conflicts(db, item, wanted, request.AcceptedConflicts, today, ct);
            if (conflicts.Count > 0) return null;

            db.Add(new ItemLoan
            {
                Id = request.Id,
                ItemId = itemId,
                Count = request.Count,
                ProductionId = request.ProductionId,
                ContactId = contact,
                LentAt = DateTimeOffset.UtcNow,
                DueOn = request.DueOn,
                ConditionOut = item.Condition,
                NoteOut = note,
            });
            await db.RecordOncePerHour(user.UserId(), ActivityAction.ItemsLent, null, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(new ClaimResultResponse(conflicts)) : problem;
    }

    private static async Task<Results<Ok<TakenBackResponse>, ValidationProblem, ProblemHttpResult>> TakeBack(
        Guid itemId, Guid loanId, TakeBackRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var note = ContactDetails.CleanNote(request.Note);
        var errors = new Dictionary<string, string[]>();
        if (request.Back < 0 || request.Lost < 0 || (long)request.Back + request.Lost is < 1 || (long)request.Back + request.Lost > request.Out)
            errors["back"] = [$"Enter how many came back or are lost, up to {request.Out} together."];
        CheckNote(note, errors);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var problem = await ItemEndpoints.Change(db, itemId, async item =>
        {
            var loan = await db.ItemLoans.SingleOrDefaultAsync(l => l.Id == loanId && l.ItemId == itemId, ct);
            if (loan is null) return TypedResults.Problem("This is no longer in the list.", statusCode: 404);
            if (loan.ClosedAt is not null || loan.Count != request.Out)
                return Refuse("Someone has taken some of this back meanwhile. Look at it again.");

            var now = DateTimeOffset.UtcNow;
            // With several pieces, the condition of a few says nothing about the others. One that did not change
            // must not undo what someone entered for the item while it was out.
            if (item.Count == 1 && request.Back == 1 && request.Condition != loan.ConditionOut) item.Condition = request.Condition;
            if (request.Back > 0 && loan.Close(request.Back, request.Condition, note, now) is { } back) db.Add(back);
            if (request.Lost > 0)
            {
                if (loan.Close(request.Lost, null, note, now) is { } lost) db.Add(lost);
                item.Count -= request.Lost;
                if (item.Count == 0) item.IsRetired = true;
                db.Record(user.UserId(), ActivityAction.ItemsWrittenOff, item.Name, count: request.Lost);
            }
            if (request.Back > 0) await db.RecordOncePerHour(user.UserId(), ActivityAction.ItemsTakenBack, null, ct);
            return null;
        }, ct);
        if (problem is not null) return problem;
        if (request.Lost == 0) return TypedResults.Ok(new TakenBackResponse([]));
        var today = Day(DateTimeOffset.UtcNow, await EventEndpoints.Zone(db, ct));
        return TypedResults.Ok(new TakenBackResponse([.. (await Reservations(db, itemId, today, ct)).Where(r => r.IsShort)]));
    }

    private static async Task<Results<Ok<ClaimResultResponse>, ValidationProblem, ProblemHttpResult>> Reserve(
        Guid itemId, ReserveRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var today = Day(DateTimeOffset.UtcNow, await EventEndpoints.Zone(db, ct));
        var errors = new Dictionary<string, string[]>();
        if (request.Count < 1) errors["count"] = ["Enter how many are needed."];
        if (request.ToDay < request.FromDay) errors["toDay"] = ["The last day cannot be before the first."];
        else if (request.ToDay < today) errors["toDay"] = ["These days are already over."];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        IReadOnlyList<ClaimResponse> conflicts = [];
        var problem = await ItemEndpoints.Change(db, itemId, async item =>
        {
            conflicts = [];
            if (await db.ItemReservations.SingleOrDefaultAsync(r => r.Id == request.Id, ct) is { } saved)
            {
                return (saved.ItemId, saved.Count, saved.ProductionId, saved.FromDay, saved.ToDay)
                    == (itemId, request.Count, request.ProductionId, request.FromDay, request.ToDay)
                    ? null
                    : AlreadySaved();
            }
            if (item.IsRetired) return Refuse("This item is retired. Bring it back into use first.");
            var title = await Current(db).Where(p => p.Id == request.ProductionId).Select(p => p.Title).SingleOrDefaultAsync(ct);
            if (title is null) return Refuse("This production is finished, cancelled or deleted.");
            if (request.Count > item.Count) return Refuse($"There {(item.Count == 1 ? "is" : "are")} only {item.Count} of this item.");
            if (await db.ItemReservations.CountAsync(r => r.ItemId == itemId && r.ToDay >= today, ct) >= MaxReservations)
                return Refuse($"An item can have up to {MaxReservations} reservations at a time.");

            var from = request.FromDay < today ? today : request.FromDay;
            var wanted = new Claim(request.Id, request.ProductionId, false, request.Count, from, request.ToDay);
            conflicts = await Conflicts(db, item, wanted, request.AcceptedConflicts, today, ct);
            if (conflicts.Count > 0) return null;

            db.Add(new ItemReservation
            {
                Id = request.Id,
                ItemId = itemId,
                ProductionId = request.ProductionId,
                Count = request.Count,
                FromDay = request.FromDay,
                ToDay = request.ToDay,
            });
            await db.RecordOncePerHour(user.UserId(), ActivityAction.ReservationsChanged, title, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(new ClaimResultResponse(conflicts)) : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RemoveReservation(
        Guid itemId, Guid reservationId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await ItemEndpoints.Change(db, itemId, async _ =>
        {
            var reservation = await db.ItemReservations.SingleOrDefaultAsync(r => r.Id == reservationId && r.ItemId == itemId, ct);
            if (reservation is null) return TypedResults.Problem("This reservation no longer exists.", statusCode: 404);
            db.Remove(reservation);
            var title = await db.Productions.Where(p => p.Id == reservation.ProductionId).Select(p => p.Title).SingleAsync(ct);
            await db.RecordOncePerHour(user.UserId(), ActivityAction.ReservationsChanged, title, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    internal static Task<int> Out(AppDbContext db, Guid itemId, CancellationToken ct) =>
        db.ItemLoans.Where(l => l.ItemId == itemId && l.ClosedAt == null).SumAsync(l => l.Count, ct);

    /// <summary>Why the item cannot be retired yet, or null.</summary>
    internal static async Task<ProblemHttpResult?> CheckUnused(AppDbContext db, Guid itemId, CancellationToken ct)
    {
        if (await Out(db, itemId, ct) is > 0 and var count) return Refuse($"{count} {(count == 1 ? "is" : "are")} still out. Take everything back first.");
        var today = Day(DateTimeOffset.UtcNow, await EventEndpoints.Zone(db, ct));
        return await db.ItemReservations.AnyAsync(
                r => r.ItemId == itemId && r.ToDay >= today && Current(db).Any(p => p.Id == r.ProductionId), ct)
            ? Refuse("It is still reserved. Remove the reservations first.")
            : null;
    }

    /// <summary>Names what is still out, for a borrower that is to be deleted. Null when nothing is.</summary>
    internal static async Task<ProblemHttpResult?> CheckReturned(AppDbContext db, IQueryable<ItemLoan> loans, CancellationToken ct)
    {
        const int shown = 3;
        var names = await db.InventoryItems.Where(i => loans.Any(l => l.ItemId == i.Id && l.ClosedAt == null))
            .OrderBy(i => i.Name).ThenBy(i => i.Id).Select(i => i.Name).ToListAsync(ct);
        if (names.Count == 0) return null;
        var rest = names.Count > shown ? $" and {names.Count - shown} more" : "";
        return Refuse($"Still out: {string.Join(", ", names.Take(shown))}{rest}. Take everything back in the inventory first.");
    }

    /// <summary>Crew see only the names in a production's team, so they cannot lend to anyone else.</summary>
    private static async Task<(ProblemHttpResult? Problem, Guid? ContactId)> FindPerson(
        AppDbContext db, TenantContext tenant, LendRequest request, CancellationToken ct)
    {
        var canChooseAnyone = tenant.Role?.CanViewContacts() == true;
        if (request.ProductionId is null && !canChooseAnyone) return (Refuse("Choose the production it is for."), null);
        if (request.TeamEntryId is { } entry)
        {
            var found = await db.ProductionMembers.Where(m => m.Id == entry && m.ProductionId == request.ProductionId)
                .Select(m => (Guid?)m.ContactId).SingleOrDefaultAsync(ct);
            return found is null ? (Refuse("This person is not in the production's team. Choose someone else."), null) : (null, found);
        }
        if (request.ContactId is not { } contact) return (null, null);
        return canChooseAnyone && await db.Contacts.AnyAsync(c => c.Id == contact, ct)
            ? (null, contact)
            : (Refuse("This person cannot be chosen any more. Choose someone else."), null);
    }

    /// <summary>Empty when there are enough pieces, or when the person has accepted every conflict there is now.</summary>
    private static async Task<IReadOnlyList<ClaimResponse>> Conflicts(
        AppDbContext db, InventoryItem item, Claim wanted, IReadOnlyList<Guid> accepted, DateOnly today, CancellationToken ct)
    {
        var claims = await Claims(db, item.Id, today, ct);
        var shortage = Claim.Shortage(item.Count, wanted, [.. claims.Select(c => c.Claim)]);
        if (shortage.All(c => accepted.Contains(c.Id))) return [];
        return
        [
            .. from c in shortage
               let named = claims.Single(n => n.Claim.Id == c.Id)
               select new ClaimResponse(c.Id, c.IsLoan, c.Count, named.Production, named.Person, c.From, c.To),
        ];
    }

    /// <summary>Which of these items there are not enough of for everything that is reserved.</summary>
    internal static async Task<List<ShortItemResponse>> Short(AppDbContext db, IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        var today = Day(DateTimeOffset.UtcNow, await EventEndpoints.Zone(db, ct));
        var items = await db.InventoryItems
            .Where(i => itemIds.Contains(i.Id) && db.ItemReservations.Any(r => r.ItemId == i.Id && r.ToDay >= today))
            .OrderBy(i => i.Name).ThenBy(i => i.Id).Select(i => new { i.Id, i.Name }).ToListAsync(ct);
        var shortItems = new List<ShortItemResponse>();
        foreach (var item in items)
        {
            var reservations = (await Reservations(db, item.Id, today, ct)).FindAll(r => r.IsShort);
            if (reservations.Count > 0) shortItems.Add(new(item.Id, item.Name, reservations));
        }
        return shortItems;
    }

    private static async Task<List<ReservationResponse>> Reservations(AppDbContext db, Guid itemId, DateOnly today, CancellationToken ct)
    {
        var owned = await db.InventoryItems.Where(i => i.Id == itemId).Select(i => i.Count).SingleOrDefaultAsync(ct);
        var isShort = Claim.ShortReservations(owned, [.. (await Claims(db, itemId, today, ct)).Select(c => c.Claim)]);
        var reservations = await (
            from r in db.ItemReservations
            where r.ItemId == itemId && r.ToDay >= today
            join p in Current(db) on r.ProductionId equals p.Id
            orderby r.FromDay, r.ToDay, r.Id
            select new { Reservation = r, p.Title }).AsNoTracking().ToListAsync(ct);
        return reservations.ConvertAll(r => new ReservationResponse(
            r.Reservation.Id, r.Reservation.Count, r.Title, r.Reservation.FromDay, r.Reservation.ToDay, isShort.Contains(r.Reservation.Id)));
    }

    private record NamedClaim(Claim Claim, string? Production, string? Person);

    /// <summary>Everything that needs pieces of the item from today on.</summary>
    private static async Task<List<NamedClaim>> Claims(AppDbContext db, Guid itemId, DateOnly today, CancellationToken ct)
    {
        var loans = await Named(db, db.ItemLoans.Where(l => l.ItemId == itemId && l.ClosedAt == null)).ToListAsync(ct);
        var reservations = await (
            from r in db.ItemReservations
            where r.ItemId == itemId && r.ToDay >= today
            join p in Current(db) on r.ProductionId equals p.Id
            select new { Reservation = r, p.Title }).AsNoTracking().ToListAsync(ct);
        return
        [
            // Overdue things may come back any time, so they only count for today.
            .. loans.Select(l => new NamedClaim(
                new Claim(l.Loan.Id, l.Loan.ProductionId, true, l.Loan.Count, today, l.Loan.DueOn < today ? today : l.Loan.DueOn),
                l.Production, l.Person)),
            .. reservations.Select(r => new NamedClaim(
                new Claim(r.Reservation.Id, r.Reservation.ProductionId, false, r.Reservation.Count,
                    r.Reservation.FromDay < today ? today : r.Reservation.FromDay, r.Reservation.ToDay),
                r.Title, null)),
        ];
    }

    private record NamedLoan(ItemLoan Loan, string? Production, string? Person);

    private static IQueryable<NamedLoan> Named(AppDbContext db, IQueryable<ItemLoan> loans) =>
        loans.AsNoTracking().Select(l => new NamedLoan(
            l, db.Productions.Where(p => p.Id == l.ProductionId).Select(p => p.Title).FirstOrDefault(),
            db.Contacts.Where(c => c.Id == l.ContactId).Select(c => c.Name).FirstOrDefault()));

    private static LoanResponse Response(NamedLoan l, bool canLend, DateOnly today, TimeZoneInfo zone) => new(
        l.Loan.Id, l.Loan.Count, Day(l.Loan.LentAt, zone), l.Loan.DueOn, l.Loan.DueOn < today, canLend ? l.Production : null,
        canLend ? l.Person : null, canLend ? l.Loan.ConditionOut : null, canLend ? l.Loan.NoteOut : null);

    private static void CheckNote(string? note, Dictionary<string, string[]> errors)
    {
        if (note?.Length > ItemLoan.NoteMaxLength) errors["note"] = [$"Use up to {ItemLoan.NoteMaxLength} characters for the note."];
    }

    internal static DateOnly Day(DateTimeOffset moment, TimeZoneInfo zone) => DateOnly.FromDateTime(WallClock.FromMoment(moment, zone));

    private static ProblemHttpResult AlreadySaved() =>
        Refuse("This was already saved, but not as it says here now. Close this and look at what was saved.");

    /// <summary>A production that is finished or cancelled needs nothing any more, whatever it once reserved.</summary>
    private static IQueryable<Production> Current(AppDbContext db) =>
        db.Productions.Where(p => p.Status != ProductionStatus.Finished && p.Status != ProductionStatus.Cancelled);

    private static ProblemHttpResult Refuse(string reason) => TypedResults.Problem(reason, statusCode: 409);
}
