using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Scheduling;

public record VenueResponse(Guid Id, string Name, string? Address, string? Note);

public record VenueRequest(
    [Required] string Name, [MaxLength(Venue.AddressMaxLength)] string? Address, [MaxLength(Venue.NoteMaxLength)] string? Note);

public static class VenueEndpoints
{
    public const int MaxVenues = 100;

    public static void MapVenueEndpoints(this IEndpointRouteBuilder organization)
    {
        var venues = organization.MapGroup("/venues");
        venues.MapGet("", List).WithName("ListVenues");

        var managed = venues.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageSchedule);
        managed.MapPost("", Create).WithName("CreateVenue").ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{venueId:guid}", Update).WithName("UpdateVenue")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{venueId:guid}", Delete).WithName("DeleteVenue")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static Task<List<VenueResponse>> List(AppDbContext db, CancellationToken ct) =>
        db.Venues.OrderBy(v => v.Name).ThenBy(v => v.Id)
            .Select(v => new VenueResponse(v.Id, v.Name, v.Address, v.Note)).ToListAsync(ct);

    private static async Task<Results<Created<VenueResponse>, ValidationProblem, ProblemHttpResult>> Create(
        VenueRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TryCleanName(request.Name, out var name)) return InvalidName();

        ProblemHttpResult? problem = null;
        VenueResponse? created = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var names = await db.Venues.Select(v => v.Name).ToListAsync(ct);
            if (names.Count >= MaxVenues)
                problem = TypedResults.Problem($"An organization can have up to {MaxVenues} venues.", statusCode: 409);
            else if (names.Contains(name, StringComparer.OrdinalIgnoreCase))
                problem = AlreadyThere(name);
            if (problem is not null) return false;

            var venue = new Venue
            {
                Name = name,
                Address = ContactDetails.CleanNote(request.Address),
                Note = ContactDetails.CleanNote(request.Note),
            };
            db.Add(venue);
            db.Record(user.UserId(), ActivityAction.VenueAdded, name);
            await db.SaveChangesAsync(ct);
            created = new VenueResponse(venue.Id, venue.Name, venue.Address, venue.Note);
            return true;
        }, ct);
        return problem is null ? TypedResults.Created((string?)null, created) : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Update(
        Guid venueId, VenueRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TryCleanName(request.Name, out var name)) return InvalidName();

        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var venue = await db.Venues.SingleOrDefaultAsync(v => v.Id == venueId, ct);
            if (venue is null)
            {
                problem = Gone();
                return false;
            }
            var others = await db.Venues.Where(v => v.Id != venueId).Select(v => v.Name).ToListAsync(ct);
            if (others.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                problem = AlreadyThere(name);
                return false;
            }
            (venue.Name, venue.Address, venue.Note) =
                (name, ContactDetails.CleanNote(request.Address), ContactDetails.CleanNote(request.Note));
            if (db.ChangeTracker.HasChanges()) db.Record(user.UserId(), ActivityAction.VenueChanged, name);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Delete(
        Guid venueId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var venue = await db.Venues.SingleOrDefaultAsync(v => v.Id == venueId, ct);
            if (venue is null)
            {
                problem = Gone();
                return false;
            }
            var events = await db.ScheduledEvents.CountAsync(e => e.VenueId == venueId, ct);
            if (events > 0)
            {
                problem = TypedResults.Problem(
                    $"{venue.Name} is used by {events} {(events == 1 ? "event" : "events")}, past ones included, so it cannot be deleted.",
                    statusCode: 409);
                return false;
            }
            db.Remove(venue);
            db.Record(user.UserId(), ActivityAction.VenueDeleted, venue.Name);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static bool TryCleanName(string? input, out string name)
    {
        name = ContactDetails.CleanName(input);
        return name.Length is > 0 and <= Venue.NameMaxLength;
    }

    private static ProblemHttpResult Gone() => TypedResults.Problem("This venue no longer exists.", statusCode: 404);

    private static ProblemHttpResult AlreadyThere(string name) =>
        TypedResults.Problem($"There is already a venue called {name}.", statusCode: 409);

    private static ValidationProblem InvalidName() => TypedResults.ValidationProblem(new Dictionary<string, string[]>
    {
        ["name"] = [$"Enter a name of up to {Venue.NameMaxLength} characters."],
    });
}
