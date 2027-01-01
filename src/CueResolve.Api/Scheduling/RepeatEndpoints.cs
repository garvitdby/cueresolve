using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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
public record EventTimes(DateTime StartsAt, DateTime EndsAt);

public record EventCheckRequest(
    Guid ProductionId, Guid? VenueId, IReadOnlyList<Guid> ContactIds, IReadOnlyList<EventTimes> Times);

/// <param name="Problem">Why nothing can be scheduled then. No reason gets past it.</param>
/// <param name="ConflictsSeen">Send it back when saving, to show that these conflicts were seen. Null without any.</param>
public record EventCheckResponse(
    DateTime StartsAt, DateTime EndsAt, string? Problem, IReadOnlyList<ConflictResponse> Conflicts, string? ConflictsSeen);

/// <param name="ConflictsSeen">From the check. Conflicts that came up since then refuse the save.</param>
public record RepeatedEventTimes(DateTime StartsAt, DateTime EndsAt, string? ConflictsSeen);

/// <param name="Id">Chosen by the page and given to the first event, so trying again after a lost answer cannot schedule them twice.</param>
/// <param name="OverrideReason">Needed when someone called cannot come to one of them. Kept only on those.</param>
public record RepeatedEventsRequest(
    Guid Id, Guid ProductionId, EventType Type, string? Title, Guid? VenueId,
    [MaxLength(ScheduledEvent.NoteMaxLength)] string? Note, IReadOnlyList<Guid> ContactIds,
    IReadOnlyList<RepeatedEventTimes> Times,
    [MaxLength(ScheduledEvent.OverrideReasonMaxLength)] string? OverrideReason);

/// <summary>Schedules the same thing on many dates. Afterwards each event stands alone.</summary>
public static class RepeatEndpoints
{
    public const int MaxEvents = 60;
    public const int MaxWeeks = 26;

    public static void MapRepeatEndpoints(this IEndpointRouteBuilder managed)
    {
        managed.MapPost("/check", Check).WithName("CheckEvents")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPost("/batch", Create).WithName("CreateEvents")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Changes nothing. A date that is impossible on its own is reported, so the others can still be chosen.</summary>
    private static async Task<Results<Ok<List<EventCheckResponse>>, ValidationProblem, ProblemHttpResult>> Check(
        EventCheckRequest request, AppDbContext db, CancellationToken ct)
    {
        if (ValidateTimes(request.Times, t => t.StartsAt) is { } invalid) return invalid;

        var zone = await EventEndpoints.Zone(db, ct);
        var (problem, _, venue) = await EventEndpoints.FindPlace(db, request.ProductionId, request.VenueId, ct);
        var people = request.ContactIds?.Distinct().ToList() ?? [];
        problem ??= await EventEndpoints.CheckTeam(db, request.ProductionId, people, ct);
        if (problem is not null) return problem;

        var errors = new Dictionary<EventTimes, string>();
        var possible = new List<(EventTimes Times, EventEndpoints.Details Details, Conflicts.Slot Slot)>();
        foreach (var times in request.Times.Distinct())
        {
            var single = new EventRequest(request.ProductionId, default, null, times.StartsAt, times.EndsAt, request.VenueId, null);
            if (EventEndpoints.Validate(single, zone, out var details) is { } error)
                errors[times] = error.ProblemDetails.Errors.Values.First()[0];
            else
                possible.Add((times, details, new(Guid.CreateVersion7(), details.StartsAt, details.EndsAt, people)));
        }

        var found = (await Find(db, request.VenueId, venue, possible.Select(p => p.Slot).ToList(),
                possible.Select(p => (p.Details.StartsAt, p.Details.EndsAt)).ToList(), zone, ct))
            .Zip(possible, (result, p) => (p.Times, result)).ToDictionary(x => x.Times, x => x.result);
        return TypedResults.Ok(request.Times.Select(times =>
        {
            if (errors.TryGetValue(times, out var error)) return new EventCheckResponse(times.StartsAt, times.EndsAt, error, [], null);
            var (clash, conflicts) = found[times];
            return new EventCheckResponse(times.StartsAt, times.EndsAt, clash, conflicts, Seen(conflicts));
        }).ToList());
    }

    /// <summary>Saves all of them or none.</summary>
    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Create(
        RepeatedEventsRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (ValidateTimes(request.Times, t => t.StartsAt) is { } invalidTimes) return invalidTimes;
        if (request.Id == Guid.Empty) return EventEndpoints.Invalid("id", "Choose an ID.");

        var zone = await EventEndpoints.Zone(db, ct);
        var planned = new List<(EventRequest Request, EventEndpoints.Details Details, string? ConflictsSeen)>();
        foreach (var times in request.Times.OrderBy(t => t.StartsAt))
        {
            var single = new EventRequest(
                request.ProductionId, request.Type, request.Title, times.StartsAt, times.EndsAt, request.VenueId, request.Note);
            if (EventEndpoints.Validate(single, zone, out var details) is { } invalid) return invalid;
            if (planned.Count > 0 && planned[^1].Details.EndsAt > details.StartsAt)
                return EventEndpoints.Invalid("times", "The events must not overlap each other.");
            planned.Add((single, details, times.ConflictsSeen));
        }
        var people = request.ContactIds?.Distinct().ToList() ?? [];
        var reason = ContactDetails.CleanNote(request.OverrideReason);

        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            if (await db.ScheduledEvents.AnyAsync(e => e.Id == request.Id, ct))
            {
                problem = TypedResults.Problem("These events were already saved. Close this to see them in the calendar.", statusCode: 409);
                return false;
            }
            (problem, var production, var venue) = await EventEndpoints.FindPlace(db, request.ProductionId, request.VenueId, ct);
            problem ??= await EventEndpoints.CheckTeam(db, request.ProductionId, people, ct);
            if (problem is null && await db.ScheduledEvents.CountAsync(ct) + planned.Count > EventEndpoints.MaxEvents)
                problem = Refused($"An organization can have up to {EventEndpoints.MaxEvents} events.");
            if (problem is not null) return false;

            var events = planned.Select((_, i) => new ScheduledEvent
            {
                Id = i == 0 ? request.Id : Guid.CreateVersion7(),
                ProductionId = request.ProductionId,
            }).ToList();
            var slots = events.Zip(planned, (e, p) => new Conflicts.Slot(e.Id, p.Details.StartsAt, p.Details.EndsAt, people)).ToList();
            var found = await Find(db, request.VenueId, venue, slots,
                planned.Select(p => (p.Details.StartsAt, p.Details.EndsAt)).ToList(), zone, ct);
            if (found.Select(f => f.Clash).FirstOrDefault(c => c is not null) is { } clash)
                problem = Refused(clash);
            else if (found.Zip(planned).Any(x => x.First.Conflicts.Count > 0 && Seen(x.First.Conflicts) != x.Second.ConflictsSeen))
                problem = Refused("Who is free has changed since you checked.");
            else if (reason is null && found.Any(f => f.Conflicts.Count > 0))
                problem = Refused("Give a reason for going ahead without everyone being free.");
            if (problem is not null) return false;

            for (var i = 0; i < events.Count; i++)
            {
                EventEndpoints.Apply(planned[i].Request, planned[i].Details, events[i]);
                if (found[i].Conflicts is { Count: > 0 } conflicts)
                    (events[i].OverrideReason, events[i].OverriddenConflicts) = (reason, conflicts.Select(c => c.Key()).ToList());
                db.Add(events[i]);
                db.AddRange(people.Select(id => new EventCall { EventId = events[i].Id, ContactId = id }));
            }
            db.Record(user.UserId(), events.Count == 1 ? ActivityAction.EventScheduled : ActivityAction.EventsScheduled,
                productionTitle: production, eventType: request.Type, eventDate: DateOnly.FromDateTime(planned[0].Request.StartsAt),
                count: events.Count == 1 ? null : events.Count);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static ProblemHttpResult Refused(string why) => TypedResults.Problem($"{why} Nothing was saved.", statusCode: 409);

    private static ValidationProblem? ValidateTimes<T>(IReadOnlyList<T>? times, Func<T, DateTime> start)
    {
        if (times is not { Count: > 0 and <= MaxEvents } || times.Any(t => t is null))
            return EventEndpoints.Invalid("times", $"Choose 1 to {MaxEvents} dates.");
        return times.Max(start).Date - times.Min(start).Date > TimeSpan.FromDays(7 * MaxWeeks)
            ? EventEndpoints.Invalid("times", $"Choose dates within {MaxWeeks} weeks.") : null;
    }

    /// <summary>What stands in the way of each slot, in the same order. Before a save this needs the organization lock.</summary>
    private static async Task<List<(string? Clash, List<ConflictResponse> Conflicts)>> Find(
        AppDbContext db, Guid? venueId, string? venue, List<Conflicts.Slot> slots,
        IReadOnlyList<(DateTimeOffset StartsAt, DateTimeOffset EndsAt)> times, TimeZoneInfo zone, CancellationToken ct)
    {
        if (slots.Count == 0) return [];
        var clashes = venueId is { } id && venue is not null
            ? await EventEndpoints.Clashes(db, null, id, venue, times, zone, ct)
            : slots.Select(_ => (string?)null).ToList();
        var conflicts = await Conflicts.Find(db, slots, zone, ct);
        return slots.Zip(clashes, (slot, clash) => (clash, conflicts[slot.EventId].ToList())).ToList();
    }

    private static string? Seen(IReadOnlyCollection<ConflictResponse> conflicts) => conflicts.Count == 0 ? null
        : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', conflicts.Select(c => c.Key()).Order()))));
}
