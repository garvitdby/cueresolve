using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Contacts;

public record ImportContactsRequest([Required, MaxLength(ContactImportEndpoints.MaxCharacters)] string Csv);

public enum ImportRowStatus { New, Skipped, Problem }

public record ImportRow(
    int Line, string Name, string? Phone, string? Email, IReadOnlyList<string> Tags, ImportRowStatus Status, string? Reason);

public record ImportPreviewResponse(IReadOnlyList<ImportRow> Rows, IReadOnlyList<string> IgnoredColumns);

public record ImportResponse(int Imported);

public static class ContactImportEndpoints
{
    public const int MaxCharacters = 1_000_000;
    // Hindi takes three bytes a letter, and JSON escapes add more.
    internal const int MaxRequestBytes = 7_000_000;

    public static void MapContactImportEndpoints(this IEndpointRouteBuilder contacts)
    {
        var import = contacts.MapGroup("/import").WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes));
        import.MapPost("/preview", Preview).WithName("PreviewContactImport").ProducesProblem(StatusCodes.Status400BadRequest);
        import.MapPost("", Import).WithName("ImportContacts")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<ImportPreviewResponse>, ProblemHttpResult>> Preview(
        ImportContactsRequest request, AppDbContext db, CancellationToken ct)
    {
        var file = ContactCsv.Read(request.Csv);
        if (file.Error is not null) return TypedResults.Problem(file.Error, statusCode: 400);

        var rows = Compare(file, await Existing(db, ct))
            .Select(r => new ImportRow(r.Row.Line, r.Row.Name, r.Row.Phone, r.Row.Email, r.Row.Tags, r.Status, r.Reason)).ToList();
        return TypedResults.Ok(new ImportPreviewResponse(rows, file.IgnoredColumns));
    }

    /// <summary>Reads the file again rather than trusting the preview, which may be out of date by now.</summary>
    private static async Task<Results<Ok<ImportResponse>, ProblemHttpResult>> Import(
        ImportContactsRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var file = ContactCsv.Read(request.Csv);
        if (file.Error is not null) return TypedResults.Problem(file.Error, statusCode: 400);

        var imported = 0;
        var saved = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var existing = await Existing(db, ct);
            var now = DateTimeOffset.UtcNow;
            var added = Compare(file, existing).Where(r => r.Status == ImportRowStatus.New).Select(r => new Contact
            {
                Name = r.Row.Name,
                Phone = r.Row.Phone,
                Email = r.Row.Email,
                Tags = r.Row.Tags,
                Note = r.Row.Note,
                CreatedAt = now,
            }).ToList();
            if (existing.Count + added.Count > ContactEndpoints.MaxContacts) return false;

            db.AddRange(added);
            if (added.Count > 0) db.Record(user.UserId(), ActivityAction.ContactsImported, count: added.Count);
            await db.SaveChangesAsync(ct);
            imported = added.Count;
            return true;
        }, ct);

        return saved
            ? TypedResults.Ok(new ImportResponse(imported))
            : TypedResults.Problem($"An organization can have up to {ContactEndpoints.MaxContacts} contacts.", statusCode: 409);
    }

    private static Task<List<Contact>> Existing(AppDbContext db, CancellationToken ct) =>
        db.Contacts.AsNoTracking().ToListAsync(ct);

    private static List<(CsvContact Row, ImportRowStatus Status, string? Reason)> Compare(CsvContacts file, List<Contact> existing)
    {
        var known = new ContactMatcher();
        foreach (var contact in existing) known.Add(contact.Name, contact.Phone, contact.Email);
        var earlier = new ContactMatcher();

        return file.Rows.Select(row =>
        {
            if (row.Problem is not null) return (row, ImportRowStatus.Problem, row.Problem);
            if (known.Match(row.Name, row.Phone, row.Email) is { } match)
                return (row, ImportRowStatus.Skipped, $"Already a contact with this {match}.");
            if (earlier.Match(row.Name, row.Phone, row.Email) is { } repeat)
                return (row, ImportRowStatus.Skipped, $"An earlier row has the same {repeat}.");
            earlier.Add(row.Name, row.Phone, row.Email);
            return (row, ImportRowStatus.New, (string?)null);
        }).ToList();
    }
}
