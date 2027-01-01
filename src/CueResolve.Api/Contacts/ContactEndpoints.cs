using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Inventory;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Scheduling;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Contacts;

public record ContactResponse(
    Guid Id, string Name, string? Phone, string? Email, IReadOnlyList<string> Tags, string? Note, bool IsMember);

/// <summary>What a member sees about themselves. It leaves out the private note.</summary>
public record OwnContactResponse(string Name, string? Phone, string? Email, IReadOnlyList<string> Tags);

public record ContactRequest(
    [Required] string Name, string? Phone, string? Email, IReadOnlyList<string> Tags,
    [MaxLength(Contact.NoteMaxLength)] string? Note);

public record MergeContactRequest(Guid DuplicateId);

public static class ContactEndpoints
{
    public const int MaxContacts = 2000;

    public static void MapContactEndpoints(this IEndpointRouteBuilder organization)
    {
        var contacts = organization.MapGroup("/contacts");
        contacts.MapGet("/me", GetOwn).WithName("GetOwnContact");
        contacts.MapGet("", List).WithName("ListContacts").RequireAuthorization(OrganizationPolicies.ViewContacts);

        var managed = contacts.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageContacts);
        managed.MapPost("", Create).WithName("CreateContact").ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{contactId:guid}", Update).WithName("UpdateContact");
        managed.MapDelete("/{contactId:guid}", Delete).WithName("DeleteContact")
            .ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPost("/{contactId:guid}/merge", Merge).WithName("MergeContact")
            .ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapContactImportEndpoints();
    }

    private static async Task<List<ContactResponse>> List(AppDbContext db, CancellationToken ct) =>
        await db.Contacts.OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new ContactResponse(c.Id, c.Name, c.Phone, c.Email, c.Tags, c.Note, c.UserId != null))
            .ToListAsync(ct);

    private static async Task<Results<Ok<OwnContactResponse>, NotFound>> GetOwn(
        ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var userId = user.UserId();
        var own = await db.Contacts.Where(c => c.UserId == userId)
            .Select(c => new OwnContactResponse(c.Name, c.Phone, c.Email, c.Tags)).SingleOrDefaultAsync(ct);
        return own is null ? TypedResults.NotFound() : TypedResults.Ok(own);
    }

    private static async Task<Results<Created<ContactResponse>, ValidationProblem, ProblemHttpResult>> Create(
        ContactRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var contact = new Contact { Name = "", CreatedAt = DateTimeOffset.UtcNow };
        var errors = Apply(request, contact);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);
        if (await db.Contacts.CountAsync(ct) >= MaxContacts)
            return TypedResults.Problem($"An organization can have up to {MaxContacts} contacts.", statusCode: 409);

        db.Add(contact);
        db.Record(user.UserId(), ActivityAction.ContactAdded, contact.Name);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created((string?)null, new ContactResponse(
            contact.Id, contact.Name, contact.Phone, contact.Email, contact.Tags, contact.Note, false));
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> Update(
        Guid contactId, ContactRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var contact = await db.Contacts.SingleOrDefaultAsync(c => c.Id == contactId, ct);
        if (contact is null) return TypedResults.NotFound();
        var errors = Apply(request, contact);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);
        if (db.ChangeTracker.HasChanges()) db.Record(user.UserId(), ActivityAction.ContactChanged, contact.Name);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> Delete(
        Guid contactId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        Contact? contact = null;
        ProblemHttpResult? stillOut = null;
        var deleted = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            contact = await db.Contacts.SingleOrDefaultAsync(c => c.Id == contactId, ct);
            if (contact is null || contact.UserId is not null) return false;
            stillOut = await LendingEndpoints.CheckReturned(db, db.ItemLoans.Where(l => l.ContactId == contactId), ct);
            if (stillOut is not null) return false;
            db.Remove(contact); // Its personal invites, team entries, calls and unavailable dates go with it. Its tasks stay, for someone else.
            db.Record(user.UserId(), ActivityAction.ContactDeleted, contact.Name);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (deleted) return TypedResults.NoContent();
        if (stillOut is not null) return stillOut;
        return contact is null
            ? TypedResults.NotFound()
            : TypedResults.Problem("This person is a member. Remove them from the organization first.", statusCode: 409);
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> Merge(
        Guid contactId, MergeContactRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (contactId == request.DuplicateId)
            return TypedResults.Problem("Choose two different contacts.", statusCode: 409);

        Contact? kept = null, duplicate = null;
        var merged = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            kept = await db.Contacts.SingleOrDefaultAsync(c => c.Id == contactId, ct);
            duplicate = await db.Contacts.SingleOrDefaultAsync(c => c.Id == request.DuplicateId, ct);
            if (kept is null || duplicate is null || (kept.UserId is not null && duplicate.UserId is not null)) return false;

            // Moved before the delete, which would take them with it. Where both have the same department, the kept one's stays.
            var keptEntries = db.ProductionMembers.Where(m => m.ContactId == kept.Id);
            await db.ProductionMembers
                .Where(m => m.ContactId == duplicate.Id
                    && !keptEntries.Any(k => k.ProductionId == m.ProductionId && k.Department == m.Department))
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.ContactId, kept.Id), ct);

            // Called twice to one event, they have to be there for the earlier time.
            var calledTwice = await (
                from call in db.EventCalls
                where call.ContactId == kept.Id
                join other in db.EventCalls on call.EventId equals other.EventId
                where other.ContactId == duplicate.Id
                join e in db.ScheduledEvents on call.EventId equals e.Id
                select new { Call = call, Other = other, IsOver = e.EndsAt <= DateTimeOffset.UtcNow }).ToListAsync(ct);
            foreach (var (call, other, isOver) in calledTwice.Select(c => (c.Call, c.Other, c.IsOver)))
                call.Absorb(other, isOver);
            await db.SaveChangesAsync(ct);
            var keptCalls = db.EventCalls.Where(c => c.ContactId == kept.Id);
            await db.EventCalls
                .Where(c => c.ContactId == duplicate.Id && !keptCalls.Any(k => k.EventId == c.EventId))
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.ContactId, kept.Id), ct);
            await db.TaskItems.Where(t => t.ContactId == duplicate.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.ContactId, kept.Id), ct);
            await db.ItemLoans.Where(l => l.ContactId == duplicate.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.ContactId, kept.Id), ct);
            await db.Unavailabilities.Where(u => u.ContactId == duplicate.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(u => u.ContactId, kept.Id), ct);

            // Who was cast twice in one character keeps the bigger part.
            var leads = db.Castings.Where(c => c.ContactId == duplicate.Id && c.Part == CastingPart.Main);
            await db.Castings.Where(c => c.ContactId == kept.Id && leads.Any(l => l.CharacterId == c.CharacterId))
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.Part, CastingPart.Main), ct);
            var keptCastings = db.Castings.Where(c => c.ContactId == kept.Id);
            await db.Castings
                .Where(c => c.ContactId == duplicate.Id && !keptCastings.Any(k => k.CharacterId == c.CharacterId))
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.ContactId, kept.Id), ct);

            // Deleted first, because a login can only be on one contact at a time.
            db.Remove(duplicate);
            await db.SaveChangesAsync(ct);
            kept.Absorb(duplicate);
            db.Record(user.UserId(), ActivityAction.ContactsMerged, kept.Name);
            if (kept.UserId is not null) await ContactLinking.RevokePersonalInvites(db, kept.Id, DateTimeOffset.UtcNow, ct);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (merged) return TypedResults.NoContent();
        return kept is null || duplicate is null
            ? TypedResults.NotFound()
            : TypedResults.Problem("Both are members with their own logins, so they cannot be merged.", statusCode: 409);
    }

    private static Dictionary<string, string[]> Apply(ContactRequest request, Contact contact)
    {
        var errors = new Dictionary<string, string[]>();
        var name = ContactDetails.CleanName(request.Name);
        if (name.Length is 0 or > Contact.NameMaxLength)
            errors["name"] = [$"Enter a name of up to {Contact.NameMaxLength} characters."];
        if (!ContactDetails.TryCleanPhone(request.Phone, out var phone))
            errors["phone"] = ["Enter one phone number, such as 98765 43210 or +44 20 7946 0958."];
        if (!ContactDetails.TryCleanEmail(request.Email, out var email))
            errors["email"] = ["Enter one email address, such as asha@example.com."];
        var tags = ContactDetails.CleanTags(request.Tags);
        if (tags.Count > Contact.MaxTags || tags.Any(t => t.Length > Contact.TagMaxLength))
            errors["tags"] = [$"Use up to {Contact.MaxTags} tags of up to {Contact.TagMaxLength} characters each."];
        if (errors.Count > 0) return errors;

        (contact.Name, contact.Phone, contact.Email) = (name, phone, email);
        contact.Tags = tags;
        contact.Note = ContactDetails.CleanNote(request.Note);
        return errors;
    }
}
