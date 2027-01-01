using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Contacts;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Inventory;

public record ImportItemsRequest([Required, MaxLength(ContactImportEndpoints.MaxCharacters)] string Csv);

/// <param name="Reason">Why it is not imported, or what was not understood about a new one.</param>
public record ImportItemRow(int Line, ItemDetails Details, ImportRowStatus Status, string? Reason);

public record ImportItemsPreviewResponse(IReadOnlyList<ImportItemRow> Rows, IReadOnlyList<string> IgnoredColumns);

public static class ItemImportEndpoints
{
    public static void MapItemImportEndpoints(this IEndpointRouteBuilder items)
    {
        var import = items.MapGroup("/import").WithMetadata(new RequestSizeLimitAttribute(ContactImportEndpoints.MaxRequestBytes));
        import.MapPost("/preview", Preview).WithName("PreviewItemImport").ProducesProblem(StatusCodes.Status400BadRequest);
        import.MapPost("", Import).WithName("ImportItems")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<ImportItemsPreviewResponse>, ProblemHttpResult>> Preview(
        ImportItemsRequest request, AppDbContext db, CancellationToken ct)
    {
        var (rows, ignored, error) = ItemCsv.Read(request.Csv);
        return error is null
            ? TypedResults.Ok(new ImportItemsPreviewResponse(await Compare(rows, db, ct), ignored))
            : TypedResults.Problem(error, statusCode: 400);
    }

    /// <summary>Reads the file again rather than trusting the preview, which may be out of date by now.</summary>
    private static async Task<Results<Ok<ImportResponse>, ProblemHttpResult>> Import(
        ImportItemsRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (rows, _, error) = ItemCsv.Read(request.Csv);
        if (error is not null) return TypedResults.Problem(error, statusCode: 400);

        var imported = 0;
        var saved = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var codes = await ItemEndpoints.Codes(db, ct);
            var added = (await Compare(rows, db, ct)).Where(r => r.Status == ImportRowStatus.New).ToList();
            if (codes.Count + added.Count > ItemEndpoints.MaxItems) return false;
            var now = DateTimeOffset.UtcNow;
            db.AddRange(added.Select(r => ItemEndpoints.New(r.Details, codes, now)));
            if (added.Count > 0) db.Record(user.UserId(), ActivityAction.ItemsImported, count: added.Count);
            await db.SaveChangesAsync(ct);
            imported = added.Count;
            return true;
        }, ct);
        return saved ? TypedResults.Ok(new ImportResponse(imported)) : ItemEndpoints.TooMany();
    }

    /// <summary>The same name in another size or place is another item.</summary>
    private static async Task<List<ImportItemRow>> Compare(List<CsvItem> rows, AppDbContext db, CancellationToken ct)
    {
        static (string, string?, string?) Key(string name, string? size, string? place) =>
            (name.ToLowerInvariant(), size?.ToLowerInvariant(), place?.ToLowerInvariant());

        var known = (await db.InventoryItems.Select(i => new { i.Name, i.Size, i.Place }).ToListAsync(ct))
            .Select(i => Key(i.Name, i.Size, i.Place)).ToHashSet();
        var earlier = new HashSet<(string, string?, string?)>();
        return rows.Select(row =>
        {
            var key = Key(row.Details.Name, row.Details.Size, row.Details.Place);
            var (status, reason) =
                row.Problem is not null ? (ImportRowStatus.Problem, row.Problem)
                : known.Contains(key) ? (ImportRowStatus.Skipped, "Already in the inventory, with the same name, size and place.")
                : !earlier.Add(key) ? (ImportRowStatus.Skipped, "An earlier row has the same name, size and place.")
                : (ImportRowStatus.New, row.Hint);
            return new ImportItemRow(row.Line, row.Details, status, reason);
        }).ToList();
    }
}
