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

/// <param name="LastDay">Included. Null for a weekly one that has no end.</param>
/// <param name="StartTime">Null, like the end time, for the whole day.</param>
/// <param name="Weekdays">Empty when it does not repeat every week.</param>
/// <param name="Reason">Only ever sent to the person themselves.</param>
public record UnavailabilityResponse(
    Guid Id, DateOnly FirstDay, DateOnly? LastDay, TimeOnly? StartTime, TimeOnly? EndTime,
    IReadOnlyList<DayOfWeek> Weekdays, string? Reason);

public record UnavailabilityRequest(
    DateOnly FirstDay, DateOnly? LastDay, TimeOnly? StartTime, TimeOnly? EndTime,
    [Required] IReadOnlyList<DayOfWeek> Weekdays, string? Reason);

/// <summary>An upcoming event the person is already called to and now cannot come to.</summary>
public record AffectedEventResponse(Guid Id, string ProductionTitle, EventType Type, DateTime StartsAt, DateTime EndsAt);

public record UnavailabilityAddedResponse(Guid Id, IReadOnlyList<AffectedEventResponse> AffectedEvents);

public static class UnavailabilityEndpoints
{
    public const int MaxPerPerson = 200;

    public static void MapUnavailabilityEndpoints(this IEndpointRouteBuilder organization)
    {
        var own = organization.MapGroup("/unavailability");
        own.MapGet("", ListOwn).WithName("ListOwnUnavailability");
        own.MapPost("", AddOwn).WithName("AddOwnUnavailability")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        own.MapDelete("/{unavailabilityId:guid}", RemoveOwn).WithName("RemoveOwnUnavailability");

        var others = organization.MapGroup("/contacts/{contactId:guid}/unavailability")
            .RequireAuthorization(OrganizationPolicies.ManageSchedule);
        others.MapGet("", ListFor).WithName("ListUnavailability");
        others.MapPost("", AddFor).WithName("AddUnavailability")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        others.MapDelete("/{unavailabilityId:guid}", RemoveFor).WithName("RemoveUnavailability");
    }

    private static Task<List<UnavailabilityResponse>> ListOwn(ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        List(db, Own(db, user), showReason: true, ct);

    private static Task<List<UnavailabilityResponse>> ListFor(Guid contactId, AppDbContext db, CancellationToken ct) =>
        List(db, db.Contacts.Where(c => c.Id == contactId), showReason: false, ct);

    private static Task<Results<Created<UnavailabilityAddedResponse>, ValidationProblem, ProblemHttpResult>> AddOwn(
        UnavailabilityRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        Add(db, user, Own(db, user), request, ct);

    private static async Task<Results<Created<UnavailabilityAddedResponse>, ValidationProblem, ProblemHttpResult>> AddFor(
        Guid contactId, UnavailabilityRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        // Whoever enters it could not read it back, and the person did not choose to share it.
        request.Reason is not null
            ? EventEndpoints.Invalid("reason", "Only the person themselves can give a reason.")
            : await Add(db, user, db.Contacts.Where(c => c.Id == contactId), request, ct);

    private static Task<Results<NoContent, NotFound>> RemoveOwn(
        Guid unavailabilityId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        Remove(db, user, Own(db, user), unavailabilityId, ct);

    private static Task<Results<NoContent, NotFound>> RemoveFor(
        Guid contactId, Guid unavailabilityId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        Remove(db, user, db.Contacts.Where(c => c.Id == contactId), unavailabilityId, ct);

    private static IQueryable<Contact> Own(AppDbContext db, ClaimsPrincipal user)
    {
        var userId = user.UserId();
        return db.Contacts.Where(c => c.UserId == userId);
    }

    private static async Task<List<UnavailabilityResponse>> List(
        AppDbContext db, IQueryable<Contact> person, bool showReason, CancellationToken ct) =>
        (await db.Unavailabilities.AsNoTracking().Where(u => person.Any(c => c.Id == u.ContactId))
            .OrderBy(u => u.FirstDay).ThenBy(u => u.StartTime).ThenBy(u => u.Id).ToListAsync(ct))
        .Select(u => new UnavailabilityResponse(
            u.Id, u.FirstDay, u.LastDay, u.StartTime, u.EndTime, u.Weekdays, showReason ? u.Reason : null))
        .ToList();

    private static async Task<Results<Created<UnavailabilityAddedResponse>, ValidationProblem, ProblemHttpResult>> Add(
        AppDbContext db, ClaimsPrincipal user, IQueryable<Contact> person, UnavailabilityRequest request, CancellationToken ct)
    {
        if (Validate(request) is { } invalid) return invalid;

        var zone = await EventEndpoints.Zone(db, ct);
        ProblemHttpResult? problem = null;
        UnavailabilityAddedResponse? added = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var contact = await person.Select(c => new { c.Id, c.Name }).SingleOrDefaultAsync(ct);
            if (contact is null)
                problem = TypedResults.Problem("This contact no longer exists.", statusCode: 404);
            else if (await db.Unavailabilities.CountAsync(u => u.ContactId == contact.Id, ct) >= MaxPerPerson)
                problem = TypedResults.Problem(
                    $"One person can have up to {MaxPerPerson} entries. Remove some old ones first.", statusCode: 409);
            if (contact is null || problem is not null) return false;

            var unavailability = new Unavailability
            {
                ContactId = contact.Id,
                FirstDay = request.FirstDay,
                LastDay = request.LastDay,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                // Weeks start on Monday here.
                Weekdays = request.Weekdays.Distinct().OrderBy(d => ((int)d + 6) % 7).ToList(),
                Reason = ContactDetails.CleanNote(request.Reason),
            };
            db.Add(unavailability);
            db.Record(user.UserId(), ActivityAction.UnavailabilityAdded, contact.Name);
            await db.SaveChangesAsync(ct);
            added = new(unavailability.Id, await Affected(db, unavailability, zone, ct));
            return true;
        }, ct);
        return problem is null ? TypedResults.Created((string?)null, added) : problem;
    }

    private static async Task<List<AffectedEventResponse>> Affected(
        AppDbContext db, Unavailability unavailability, TimeZoneInfo zone, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var upcoming = await (
            from call in db.EventCalls
            where call.ContactId == unavailability.ContactId
            join e in db.ScheduledEvents on call.EventId equals e.Id
            where !e.IsCancelled && e.EndsAt > now
            join p in db.Productions on e.ProductionId equals p.Id
            orderby e.StartsAt, e.Id
            select new { e.Id, p.Title, e.Type, e.StartsAt, call.CallOffset, e.EndsAt }).ToListAsync(ct);
        return upcoming
            .Select(e => new AffectedEventResponse(
                e.Id, e.Title, e.Type, WallClock.FromMoment(EventCall.StartsAt(e.StartsAt, e.CallOffset, zone), zone), WallClock.FromMoment(e.EndsAt, zone)))
            .Where(e => unavailability.Overlapping(e.StartsAt, e.EndsAt).Any())
            .ToList();
    }

    private static async Task<Results<NoContent, NotFound>> Remove(
        AppDbContext db, ClaimsPrincipal user, IQueryable<Contact> person, Guid unavailabilityId, CancellationToken ct)
    {
        var removed = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var contact = await person.Select(c => new { c.Id, c.Name }).SingleOrDefaultAsync(ct);
            if (contact is null) return false;
            var unavailability = await db.Unavailabilities
                .SingleOrDefaultAsync(u => u.Id == unavailabilityId && u.ContactId == contact.Id, ct);
            if (unavailability is null) return false;
            db.Remove(unavailability);
            db.Record(user.UserId(), ActivityAction.UnavailabilityRemoved, contact.Name);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return removed ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static ValidationProblem? Validate(UnavailabilityRequest request)
    {
        static bool IsKnown(DateOnly day) => day.Year is >= EventEndpoints.FirstYear and < EventEndpoints.LastYear;
        var isWeekly = request.Weekdays.Count > 0;

        if (!IsKnown(request.FirstDay))
            return EventEndpoints.Invalid("firstDay", $"Choose a date between {EventEndpoints.FirstYear} and {EventEndpoints.LastYear}.");
        if (request.LastDay is null && !isWeekly)
            return EventEndpoints.Invalid("lastDay", "Choose the last day.");
        if (request.LastDay is { } last && (!IsKnown(last) || last < request.FirstDay))
            return EventEndpoints.Invalid("lastDay", "The last day cannot be before the first.");
        if (request.StartTime is null != request.EndTime is null || request.EndTime <= request.StartTime)
            return EventEndpoints.Invalid("endTime", "The end must be after the start, on the same day.");
        if (!isWeekly && request.StartTime is not null && request.LastDay != request.FirstDay)
            return EventEndpoints.Invalid("lastDay", "Times are only possible for a single day or for every week.");
        if (isWeekly && request.LastDay is { } end && end.DayNumber - request.FirstDay.DayNumber < 6
            && !Enumerable.Range(0, end.DayNumber - request.FirstDay.DayNumber + 1)
                .Any(n => request.Weekdays.Contains(request.FirstDay.AddDays(n).DayOfWeek)))
            return EventEndpoints.Invalid("weekdays", "None of these weekdays fall between the two dates.");
        if (ContactDetails.CleanNote(request.Reason)?.Length > Unavailability.ReasonMaxLength)
            return EventEndpoints.Invalid("reason", $"Use up to {Unavailability.ReasonMaxLength} characters for the reason.");
        return null;
    }
}
