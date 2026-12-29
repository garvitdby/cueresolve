using System.ComponentModel.DataAnnotations;
using System.Globalization;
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

/// <param name="StartsAt">What a clock shows in the organization's time zone, without an offset. The same goes for the end.</param>
public record EventResponse(
    Guid Id, Guid ProductionId, string ProductionTitle, EventType Type, string? Title, DateTime StartsAt, DateTime EndsAt,
    Guid? VenueId, string? VenueName, string? Note, bool IsCancelled);

/// <param name="StartsAt">What a clock shows in the organization's time zone, without an offset. The same goes for the end.</param>
public record EventRequest(
    Guid ProductionId, EventType Type, string? Title, DateTime StartsAt, DateTime EndsAt, Guid? VenueId,
    [MaxLength(ScheduledEvent.NoteMaxLength)] string? Note);

public record EventCancellationRequest(bool IsCancelled);

public static class EventEndpoints
{
    public const int MaxEvents = 5000;
    public const int MaxDays = 100;
    private const int FirstYear = 2000;
    private const int LastYear = 2100;

    public static void MapEventEndpoints(this IEndpointRouteBuilder organization)
    {
        var events = organization.MapGroup("/events");
        events.MapGet("", List).WithName("ListEvents");

        var managed = events.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageSchedule);
        managed.MapPost("", Create).WithName("CreateEvent")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{eventId:guid}", Update).WithName("UpdateEvent")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        // Separate from the other details, so cancelling cannot undo someone else's edit, nor an edit a cancellation.
        managed.MapPut("/{eventId:guid}/cancellation", SetCancelled).WithName("SetEventCancelled")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{eventId:guid}", Delete).WithName("DeleteEvent");
    }

    /// <summary>Everything that touches the days from the first up to, but not including, the last.</summary>
    private static async Task<Results<Ok<List<EventResponse>>, ValidationProblem>> List(
        DateOnly from, DateOnly to, AppDbContext db, CancellationToken ct)
    {
        if (from.Year < FirstYear || to.Year > LastYear || to <= from || to.DayNumber - from.DayNumber > MaxDays)
            return Invalid("to", $"Ask for 1 to {MaxDays} days between {FirstYear} and {LastYear}.");

        var zone = await Zone(db, ct);
        var (start, end) = (WallClock.StartOfDay(from, zone), WallClock.StartOfDay(to, zone));
        var rows = await (
            from e in db.ScheduledEvents
            where e.StartsAt < end && e.EndsAt > start
            join p in db.Productions on e.ProductionId equals p.Id
            join v in db.Venues on e.VenueId equals v.Id into venues
            from v in venues.DefaultIfEmpty()
            orderby e.StartsAt, e.Id
            select new { Event = e, p.Title, VenueName = v == null ? null : v.Name })
            .AsNoTracking().ToListAsync(ct);
        return TypedResults.Ok(rows.Select(r => ToResponse(r.Event, r.Title, r.VenueName, zone)).ToList());
    }

    private static async Task<Results<Created<EventResponse>, ValidationProblem, ProblemHttpResult>> Create(
        EventRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var zone = await Zone(db, ct);
        if (Validate(request, zone, out var details) is { } invalid) return invalid;

        ProblemHttpResult? problem = null;
        EventResponse? created = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            (problem, var production, var venue) = await Check(db, null, request, details, false, zone, ct);
            if (problem is null && await db.ScheduledEvents.CountAsync(ct) >= MaxEvents)
                problem = TypedResults.Problem($"An organization can have up to {MaxEvents} events.", statusCode: 409);
            if (problem is not null) return false;

            var scheduled = new ScheduledEvent { ProductionId = request.ProductionId };
            Apply(request, details, scheduled);
            db.Add(scheduled);
            Record(db, user, ActivityAction.EventScheduled, scheduled, production, zone);
            await db.SaveChangesAsync(ct);
            created = ToResponse(scheduled, production, venue, zone);
            return true;
        }, ct);
        return problem is null ? TypedResults.Created((string?)null, created) : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Update(
        Guid eventId, EventRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var zone = await Zone(db, ct);
        if (Validate(request, zone, out var details) is { } invalid) return invalid;

        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var scheduled = await db.ScheduledEvents.SingleOrDefaultAsync(e => e.Id == eventId, ct);
            if (scheduled is null)
            {
                problem = Gone();
                return false;
            }
            (problem, var production, _) = await Check(db, eventId, request, details, scheduled.IsCancelled, zone, ct);
            if (problem is not null) return false;

            Apply(request, details, scheduled);
            if (db.ChangeTracker.HasChanges()) Record(db, user, ActivityAction.EventChanged, scheduled, production, zone);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SetCancelled(
        Guid eventId, EventCancellationRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var zone = await Zone(db, ct);
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var scheduled = await db.ScheduledEvents.SingleOrDefaultAsync(e => e.Id == eventId, ct);
            if (scheduled is null)
            {
                problem = Gone();
                return false;
            }
            if (scheduled.IsCancelled == request.IsCancelled) return true;
            if (!request.IsCancelled && scheduled.VenueId is { } venueId)
            {
                var venue = await db.Venues.Where(v => v.Id == venueId).Select(v => v.Name).SingleAsync(ct);
                problem = await Clash(db, eventId, venueId, venue, scheduled.StartsAt, scheduled.EndsAt, zone, ct);
                if (problem is not null) return false;
            }
            scheduled.IsCancelled = request.IsCancelled;
            var production = await db.Productions.Where(p => p.Id == scheduled.ProductionId).Select(p => p.Title).SingleAsync(ct);
            var action = request.IsCancelled ? ActivityAction.EventCancelled : ActivityAction.EventRestored;
            Record(db, user, action, scheduled, production, zone);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        Guid eventId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var zone = await Zone(db, ct);
        var deleted = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var scheduled = await db.ScheduledEvents.SingleOrDefaultAsync(e => e.Id == eventId, ct);
            if (scheduled is null) return false;
            var production = await db.Productions.Where(p => p.Id == scheduled.ProductionId).Select(p => p.Title).SingleAsync(ct);
            db.Remove(scheduled);
            Record(db, user, ActivityAction.EventDeleted, scheduled, production, zone);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private record Details(string? Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    private static ValidationProblem? Validate(EventRequest request, TimeZoneInfo zone, out Details details)
    {
        details = new Details(null, default, default);
        var title = ContactDetails.CleanName(request.Title);
        if (title.Length > ScheduledEvent.TitleMaxLength)
            return Invalid("title", $"Use up to {ScheduledEvent.TitleMaxLength} characters for the title.");
        if (request.StartsAt.Year is < FirstYear or >= LastYear)
            return Invalid("startsAt", $"Choose a date between {FirstYear} and {LastYear}.");
        if (request.EndsAt <= request.StartsAt || request.EndsAt - request.StartsAt >= TimeSpan.FromDays(1))
            return Invalid("endsAt", "The end must be after the start, and less than 24 hours later.");
        if (!WallClock.TryToMoment(request.StartsAt, zone, out var startsAt))
            return Invalid("startsAt", "The start is not a time that exists in your organization’s time zone.");
        if (!WallClock.TryToMoment(request.EndsAt, zone, out var endsAt))
            return Invalid("endsAt", "The end is not a time that exists in your organization’s time zone.");
        details = new Details(title.Length == 0 ? null : title, startsAt, endsAt);
        return null;
    }

    private static async Task<(ProblemHttpResult? Problem, string Production, string? Venue)> Check(
        AppDbContext db, Guid? eventId, EventRequest request, Details details, bool isCancelled, TimeZoneInfo zone,
        CancellationToken ct)
    {
        var production = await db.Productions.Where(p => p.Id == request.ProductionId).Select(p => p.Title).SingleOrDefaultAsync(ct);
        if (production is null)
            return (TypedResults.Problem("This production no longer exists.", statusCode: 404), "", null);
        if (request.VenueId is not { } venueId) return (null, production, null);

        var venue = await db.Venues.Where(v => v.Id == venueId).Select(v => v.Name).SingleOrDefaultAsync(ct);
        if (venue is null)
            return (TypedResults.Problem("This venue no longer exists.", statusCode: 404), production, null);
        var clash = isCancelled ? null : await Clash(db, eventId, venueId, venue, details.StartsAt, details.EndsAt, zone, ct);
        return (clash, production, venue);
    }

    /// <summary>Needs the organization lock. The database has the last word on overlaps; this explains them.</summary>
    private static async Task<ProblemHttpResult?> Clash(
        AppDbContext db, Guid? eventId, Guid venueId, string venue, DateTimeOffset startsAt, DateTimeOffset endsAt,
        TimeZoneInfo zone, CancellationToken ct)
    {
        var clash = await db.ScheduledEvents
            .Where(e => e.VenueId == venueId && !e.IsCancelled && e.Id != eventId
                && e.StartsAt < endsAt && e.EndsAt > startsAt)
            .OrderBy(e => e.StartsAt)
            .Join(db.Productions, e => e.ProductionId, p => p.Id, (e, p) => new { e.StartsAt, e.EndsAt, p.Title })
            .FirstOrDefaultAsync(ct);
        if (clash is null) return null;

        var (start, end) = (WallClock.FromMoment(clash.StartsAt, zone), WallClock.FromMoment(clash.EndsAt, zone));
        return TypedResults.Problem(
            $"{venue} is already booked {Time(start)} to {Time(end)} on {start.ToString("d MMM", CultureInfo.InvariantCulture)} for {clash.Title}.",
            statusCode: 409);
    }

    private static ProblemHttpResult Gone() => TypedResults.Problem("This event no longer exists.", statusCode: 404);

    private static string Time(DateTime time) => time.ToString("h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant();

    private static void Apply(EventRequest request, Details details, ScheduledEvent scheduled)
    {
        (scheduled.ProductionId, scheduled.Type, scheduled.VenueId) = (request.ProductionId, request.Type, request.VenueId);
        (scheduled.Title, scheduled.StartsAt, scheduled.EndsAt) = (details.Title, details.StartsAt, details.EndsAt);
        scheduled.Note = ContactDetails.CleanNote(request.Note);
    }

    private static void Record(
        AppDbContext db, ClaimsPrincipal user, ActivityAction action, ScheduledEvent scheduled, string production, TimeZoneInfo zone) =>
        db.Record(user.UserId(), action, productionTitle: production, eventType: scheduled.Type,
            eventDate: DateOnly.FromDateTime(WallClock.FromMoment(scheduled.StartsAt, zone)));

    private static EventResponse ToResponse(ScheduledEvent e, string production, string? venue, TimeZoneInfo zone) => new(
        e.Id, e.ProductionId, production, e.Type, e.Title,
        WallClock.FromMoment(e.StartsAt, zone), WallClock.FromMoment(e.EndsAt, zone),
        e.VenueId, venue, e.Note, e.IsCancelled);

    private static async Task<TimeZoneInfo> Zone(AppDbContext db, CancellationToken ct) =>
        TimeZoneInfo.FindSystemTimeZoneById(await db.Organizations.Select(o => o.TimeZone).SingleAsync(ct));

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
