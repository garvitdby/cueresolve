using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Scheduling;

/// <param name="StartsAt">What a clock shows in the organization's time zone, without an offset. The same goes for the end.</param>
/// <param name="Conflicts">Null, like the override reason, for members who do not manage the schedule.</param>
/// <param name="AcceptsReplies">Whether people can still say if they come.</param>
/// <param name="Scenes">What is rehearsed or played, in the order of their times and then of the script.</param>
/// <param name="HasReport">Whether it has attendance or a report. Null for members who do not manage reports.</param>
/// <param name="OverrideReason">Only while a conflict it was given for is still there, or the event is cancelled and may be restored.</param>
public record EventResponse(
    Guid Id, Guid ProductionId, string ProductionTitle, EventType Type, string? Title, DateTime StartsAt, DateTime EndsAt,
    Guid? VenueId, string? VenueName, string? Note, bool IsCancelled, IReadOnlyList<CalledPersonResponse> Called,
    IReadOnlyList<EventSceneResponse> Scenes, bool AcceptsReplies, IReadOnlyList<ConflictResponse>? Conflicts, string? OverrideReason,
    bool? HasReport);

/// <summary>Every member can read this, so it must never hold contact details beyond the name.</summary>
/// <param name="ContactId">Null for members who do not manage the schedule.</param>
/// <param name="StartsAt">When a clock shows they are called.</param>
/// <param name="CallOffset">The same in minutes from the event's start. Null when they are called for the start.</param>
/// <param name="Reply">Null without an answer, and for members who do not manage the schedule also when it is someone else’s.</param>
public record CalledPersonResponse(string Name, bool IsYou, Guid? ContactId, DateTime StartsAt, int? CallOffset, CallReply? Reply);

/// <param name="CallOffset">Minutes from the event's start, and less than 0 before it. Null calls them for the start.</param>
public record CallTimeRequest(Guid ContactId, int? CallOffset);

/// <param name="StartsAt">What a clock shows in the organization's time zone, without an offset. The same goes for the end.</param>
/// <param name="ContactIds">Who is called. Left out, as pages opened before this existed do, it changes nothing.</param>
/// <param name="OverrideReason">Needed when someone called cannot come.</param>
/// <param name="CallTimes">Only of people whose time changes, so it cannot undo what someone else changed meanwhile.</param>
/// <param name="Scenes">All of them, in the order of the script. Left out, it changes nothing.</param>
public record EventRequest(
    Guid ProductionId, EventType Type, string? Title, DateTime StartsAt, DateTime EndsAt, Guid? VenueId,
    [MaxLength(ScheduledEvent.NoteMaxLength)] string? Note, IReadOnlyList<Guid>? ContactIds = null,
    [MaxLength(ScheduledEvent.OverrideReasonMaxLength)] string? OverrideReason = null,
    IReadOnlyList<CallTimeRequest>? CallTimes = null, IReadOnlyList<EventSceneRequest>? Scenes = null);

public record EventCancellationRequest(
    bool IsCancelled, [MaxLength(ScheduledEvent.OverrideReasonMaxLength)] string? OverrideReason = null);

/// <param name="HasMore">Whether there are later events than these.</param>
public record MyScheduleResponse(IReadOnlyList<EventResponse> Events, bool HasMore);

public static class EventEndpoints
{
    public const int MaxEvents = 5000;
    public const int MaxDays = 100;
    public const int MaxOwnEvents = 100;
    internal const int FirstYear = 2000;
    internal const int LastYear = 2100;

    public static void MapEventEndpoints(this IEndpointRouteBuilder organization)
    {
        var events = organization.MapGroup("/events");
        events.MapGet("", List).WithName("ListEvents");
        events.MapCallSheetEndpoints();
        events.MapReportEndpoints();
        organization.MapGet("/my-schedule", ListOwn).WithName("GetMySchedule");

        var managed = events.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageSchedule);
        managed.MapPost("", Create).WithName("CreateEvent")
            .ProducesProblem(StatusCodes.Status404NotFound).Produces<ConflictProblem>(StatusCodes.Status409Conflict, "application/problem+json");
        managed.MapPut("/{eventId:guid}", Update).WithName("UpdateEvent")
            .ProducesProblem(StatusCodes.Status404NotFound).Produces<ConflictProblem>(StatusCodes.Status409Conflict, "application/problem+json");
        // Separate from the other details, so cancelling cannot undo someone else's edit, nor an edit a cancellation.
        managed.MapPut("/{eventId:guid}/cancellation", SetCancelled).WithName("SetEventCancelled")
            .ProducesProblem(StatusCodes.Status404NotFound).Produces<ConflictProblem>(StatusCodes.Status409Conflict, "application/problem+json");
        managed.MapDelete("/{eventId:guid}", Delete).WithName("DeleteEvent");
        managed.MapRepeatEndpoints();
        managed.MapCallSheetManagement();
    }

    /// <summary>Everything that touches the days from the first up to, but not including, the last.</summary>
    private static async Task<Results<Ok<List<EventResponse>>, ValidationProblem>> List(
        DateOnly from, DateOnly to, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (from.Year < FirstYear || to.Year > LastYear || to <= from || to.DayNumber - from.DayNumber > MaxDays)
            return Invalid("to", $"Ask for 1 to {MaxDays} days between {FirstYear} and {LastYear}.");

        var zone = await Zone(db, ct);
        var (start, end) = (WallClock.StartOfDay(from, zone), WallClock.StartOfDay(to, zone));
        var events = db.ScheduledEvents.Where(e => e.StartsAt < end && e.EndsAt > start);
        return TypedResults.Ok(await Read(db, events, zone, user, tenant, ct));
    }

    /// <summary>What the caller is called to, from the start of today in the organization's time zone.</summary>
    private static async Task<MyScheduleResponse> ListOwn(
        ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var zone = await Zone(db, ct);
        var today = WallClock.StartOfDay(DateOnly.FromDateTime(WallClock.FromMoment(DateTimeOffset.UtcNow, zone)), zone);
        var events = CalledTo(db, user.UserId())
            .Where(e => e.EndsAt > today)
            .OrderBy(e => e.StartsAt).ThenBy(e => e.Id).Take(MaxOwnEvents + 1);
        var found = await Read(db, events, zone, user, tenant, ct);
        return new(found.Take(MaxOwnEvents).ToList(), found.Count > MaxOwnEvents);
    }

    internal static IQueryable<ScheduledEvent> CalledTo(AppDbContext db, Guid userId)
    {
        var calls = db.EventCalls.Where(call => db.Contacts.Any(c => c.Id == call.ContactId && c.UserId == userId));
        return db.ScheduledEvents.Where(e => calls.Any(call => call.EventId == e.Id));
    }

    internal static async Task<List<EventResponse>> Read(
        AppDbContext db, IQueryable<ScheduledEvent> events, TimeZoneInfo zone, ClaimsPrincipal user, TenantContext tenant,
        CancellationToken ct)
    {
        var rows = await (
            from e in events
            join p in db.Productions on e.ProductionId equals p.Id
            join v in db.Venues on e.VenueId equals v.Id into venues
            from v in venues.DefaultIfEmpty()
            orderby e.StartsAt, e.Id
            select new { Event = e, p.Title, VenueName = v == null ? null : v.Name })
            .AsNoTracking().ToListAsync(ct);

        var userId = user.UserId();
        var ids = rows.Select(r => r.Event.Id).ToList();
        var called = (await (
            from call in db.EventCalls
            where ids.Contains(call.EventId)
            join c in db.Contacts on call.ContactId equals c.Id
            orderby c.Name, c.Id
            select new { call.EventId, c.Id, c.Name, call.CallOffset, call.Reply, IsYou = c.UserId == userId })
            .ToListAsync(ct)).ToLookup(c => c.EventId);
        var scenes = await EventScenes.Read(db, rows.Select(r => r.Event).ToList(), zone, ct);

        var manages = tenant.Role?.CanManageSchedule() == true;
        var reported = tenant.Role?.CanManageReports() != true ? null : (await db.ScheduledEvents
            .Where(e => ids.Contains(e.Id)).Where(ReportEndpoints.HasReport(db)).Select(e => e.Id).ToListAsync(ct)).ToHashSet();
        var conflicts = !manages ? null : await Conflicts.Find(db, rows.Where(r => !r.Event.IsCancelled)
            .Select(r => new Conflicts.Slot(
                r.Event.Id, r.Event.EndsAt,
                called[r.Event.Id].Select(c => new Conflicts.Person(c.Id, EventCall.StartsAt(r.Event.StartsAt, c.CallOffset, zone))).ToList()))
            .ToList(), zone, ct);

        List<ConflictResponse>? ConflictsOf(ScheduledEvent e) => conflicts?[e.Id]
            .Select(c => c with { IsOverridden = e.OverriddenConflicts?.Contains(c.Key()) == true }).ToList();

        return rows.Select(r => (r.Event, r.Title, r.VenueName, Conflicts: ConflictsOf(r.Event))).Select(r => new EventResponse(
            r.Event.Id, r.Event.ProductionId, r.Title, r.Event.Type, r.Event.Title,
            WallClock.FromMoment(r.Event.StartsAt, zone), WallClock.FromMoment(r.Event.EndsAt, zone),
            r.Event.VenueId, r.VenueName, r.Event.Note, r.Event.IsCancelled,
            called[r.Event.Id].Select(c => new CalledPersonResponse(c.Name, c.IsYou, manages ? c.Id : null,
                WallClock.FromMoment(EventCall.StartsAt(r.Event.StartsAt, c.CallOffset, zone), zone), c.CallOffset,
                manages || c.IsYou ? c.Reply : null)).ToList(),
            scenes[r.Event.Id].ToList(), AcceptsReplies(r.Event),
            r.Conflicts, manages && (r.Event.IsCancelled || r.Conflicts!.Any(c => c.IsOverridden)) ? r.Event.OverrideReason : null,
            reported?.Contains(r.Event.Id))).ToList();
    }

    internal static bool AcceptsReplies(ScheduledEvent scheduled) => !scheduled.IsCancelled && scheduled.EndsAt > DateTimeOffset.UtcNow;

    private static async Task<Results<Created<EventResponse>, ValidationProblem, ProblemHttpResult>> Create(
        EventRequest request, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var zone = await Zone(db, ct);
        if (Validate(request, zone, out var details) is { } invalid) return invalid;

        ProblemHttpResult? problem = null;
        EventResponse? created = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            (problem, var production) = await Check(db, null, request, details, false, zone, ct);
            if (problem is null && await db.ScheduledEvents.CountAsync(ct) >= MaxEvents)
                problem = TypedResults.Problem($"An organization can have up to {MaxEvents} events.", statusCode: 409);
            if (problem is not null) return false;

            var scheduled = new ScheduledEvent { ProductionId = request.ProductionId };
            problem = await Call(db, scheduled, request, details, zone, ct)
                ?? await EventScenes.Save(db, scheduled, request, details, zone, ct);
            if (problem is not null) return false;
            Apply(request, details, scheduled);
            db.Add(scheduled);
            Record(db, user, ActivityAction.EventScheduled, scheduled, production, zone);
            await db.SaveChangesAsync(ct);
            created = (await Read(db, db.ScheduledEvents.Where(e => e.Id == scheduled.Id), zone, user, tenant, ct)).Single();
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
            (problem, var production) = await Check(db, eventId, request, details, scheduled.IsCancelled, zone, ct);
            problem ??= await Call(db, scheduled, request, details, zone, ct)
                ?? await EventScenes.Save(db, scheduled, request, details, zone, ct);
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
            if (!request.IsCancelled)
            {
                var called = await db.EventCalls.Where(c => c.EventId == eventId).ToListAsync(ct);
                problem = await CheckPeople(
                    db, scheduled, scheduled.EndsAt,
                    called.Select(c => new Conflicts.Person(c.ContactId, EventCall.StartsAt(scheduled.StartsAt, c.CallOffset, zone))).ToList(),
                    request.OverrideReason, true, zone, ct);
                if (problem is not null) return false;
                // They were told it is not happening, so they have to say again whether they come.
                if (scheduled.EndsAt > DateTimeOffset.UtcNow) foreach (var call in called) call.Answer(null, default);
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

    internal record Details(string? Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    internal static ValidationProblem? Validate(EventRequest request, TimeZoneInfo zone, out Details details)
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

    /// <summary>Changes who is called. Needs the organization lock, and the event as it was before this request.</summary>
    private static async Task<ProblemHttpResult?> Call(
        AppDbContext db, ScheduledEvent scheduled, EventRequest request, Details details, TimeZoneInfo zone, CancellationToken ct)
    {
        var current = await db.EventCalls.Where(c => c.EventId == scheduled.Id).ToListAsync(ct);
        var before = current.Select(c => c.ContactId).ToHashSet();
        var after = request.ContactIds?.ToHashSet() ?? before;
        var added = after.Except(before).ToList();

        if (current.Where(c => c.Attendance is not null && !after.Contains(c.ContactId)).Select(c => c.ContactId).ToList() is { Count: > 0 } attended)
        {
            var name = await db.Contacts.Where(c => attended.Contains(c.Id)).OrderBy(c => c.Name).Select(c => c.Name).FirstAsync(ct);
            return TypedResults.Problem($"{name} has attendance in the report. Clear it there before you take them off.", statusCode: 409);
        }

        // Another production is another rehearsal, so nobody keeps a time from the old one.
        var times = current.Where(_ => scheduled.ProductionId == request.ProductionId).ToDictionary(c => c.ContactId, c => c.CallOffset);
        foreach (var (contactId, offset) in request.CallTimes ?? []) times[contactId] = offset == 0 ? null : offset;
        int? OffsetOf(Guid id) => times.GetValueOrDefault(id);
        if (after.Where(id => OffsetOf(id) is { } offset && (offset < -EventCall.MaxMinutesEarly || offset >= 24 * 60
            || EventCall.StartsAt(details.StartsAt, offset, zone) >= details.EndsAt)).ToList() is { Count: > 0 } outside)
        {
            var name = await db.Contacts.Where(c => outside.Contains(c.Id)).OrderBy(c => c.Name).Select(c => c.Name).FirstOrDefaultAsync(ct);
            return TypedResults.Problem(
                $"{name ?? "Someone"} must be called before the event ends, and at most {EventCall.MaxMinutesEarly / 60} hours before it starts.",
                statusCode: 409);
        }

        // A later start on the same day is a delay, which everyone has to hear about.
        var days = Days(scheduled.StartsAt, details.StartsAt, zone);
        var opensAt = after.Select(id => EventCall.StartsAt(details.StartsAt, OffsetOf(id), zone)).Append(details.StartsAt).Min();
        if ((scheduled.ProductionId != request.ProductionId || (days != 0 && opensAt > DateTimeOffset.UtcNow))
            && await db.ScheduledEvents.Where(e => e.Id == scheduled.Id).AnyAsync(ReportEndpoints.HasReport(db), ct))
            return TypedResults.Problem(
                "This event has attendance or a report, so it took place. Schedule a new event instead of moving this one.", statusCode: 409);
        // The date was wrong, so the actual times were on the wrong day too.
        if (days != 0 && await db.RehearsalReports.SingleOrDefaultAsync(r => r.EventId == scheduled.Id, ct) is { } report)
        {
            report.StartedAt = Moved(report.StartedAt);
            report.EndedAt = Moved(report.EndedAt);
            DateTimeOffset? Moved(DateTimeOffset? at) => at is { } moment ? WallClock.Add(moment, days * 24 * 60, zone) : null;
        }

        // Someone who left the team stays on past events, but must not come back by moving one into the future.
        var isMoved = scheduled.StartsAt != details.StartsAt || scheduled.EndsAt != details.EndsAt;
        var checksAll = scheduled.ProductionId != request.ProductionId || (isMoved && details.StartsAt > DateTimeOffset.UtcNow);
        var toCheck = checksAll ? after.ToList() : added;
        if (await CheckTeam(db, request.ProductionId, toCheck, ct) is { } outsider) return outsider;

        if (!scheduled.IsCancelled && (isMoved || !after.SetEquals(before) || current.Any(c => c.CallOffset != OffsetOf(c.ContactId))))
        {
            // Taking someone off, or calling them later, can only solve conflicts, so it never needs a reason.
            var isEarlier = current.Any(c => after.Contains(c.ContactId) && (OffsetOf(c.ContactId) ?? 0) < (c.CallOffset ?? 0));
            var people = after.Select(id => new Conflicts.Person(id, EventCall.StartsAt(details.StartsAt, OffsetOf(id), zone))).ToList();
            var problem = await CheckPeople(db, scheduled, details.EndsAt, people, request.OverrideReason,
                isMoved || isEarlier || added.Count > 0, zone, ct);
            if (problem is not null) return problem;
        }

        db.RemoveRange(current.Where(c => !after.Contains(c.ContactId)));
        db.AddRange(added.Select(id => new EventCall { EventId = scheduled.Id, ContactId = id, CallOffset = OffsetOf(id) }));
        // Nobody has agreed to what it is now. Correcting one that is over keeps the answers as a record.
        var isOther = isMoved || scheduled.VenueId != request.VenueId || scheduled.ProductionId != request.ProductionId;
        foreach (var call in current)
        {
            var isOwnTimeOther = call.CallOffset != OffsetOf(call.ContactId);
            call.CallOffset = OffsetOf(call.ContactId);
            if ((isOther || isOwnTimeOther) && details.EndsAt > DateTimeOffset.UtcNow) call.Answer(null, default);
        }
        return null;
    }

    private static int Days(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(WallClock.FromMoment(to, zone)).DayNumber - DateOnly.FromDateTime(WallClock.FromMoment(from, zone)).DayNumber;

    internal static async Task<ProblemHttpResult?> CheckTeam(
        AppDbContext db, Guid productionId, IReadOnlyCollection<Guid> contactIds, CancellationToken ct)
    {
        var inTeam = await db.ProductionMembers
            .Where(m => m.ProductionId == productionId && contactIds.Contains(m.ContactId))
            .Select(m => m.ContactId).Distinct().CountAsync(ct);
        return inTeam == contactIds.Count ? null
            : TypedResults.Problem("Someone you called is not in this production’s team.", statusCode: 409);
    }

    /// <summary>Refuses people who cannot come unless there is a reason, which is then kept on the event.</summary>
    private static async Task<ProblemHttpResult?> CheckPeople(
        AppDbContext db, ScheduledEvent scheduled, DateTimeOffset endsAt, IReadOnlyCollection<Conflicts.Person> people,
        string? overrideReason, bool needsReason, TimeZoneInfo zone, CancellationToken ct)
    {
        var found = await Conflicts.Find(db, [new(scheduled.Id, endsAt, people)], zone, ct);
        var conflicts = found[scheduled.Id].ToList();
        if (conflicts.Count == 0)
        {
            (scheduled.OverrideReason, scheduled.OverriddenConflicts) = (null, null);
            return null;
        }
        if (!needsReason) return null;
        if (ContactDetails.CleanNote(overrideReason) is not { } reason)
            return TypedResults.Problem(Conflicts.Summary(conflicts), statusCode: 409,
                extensions: new Dictionary<string, object?> { ["conflicts"] = conflicts });
        (scheduled.OverrideReason, scheduled.OverriddenConflicts) = (reason, conflicts.Select(c => c.Key()).ToList());
        return null;
    }

    private static async Task<(ProblemHttpResult? Problem, string Production)> Check(
        AppDbContext db, Guid? eventId, EventRequest request, Details details, bool isCancelled, TimeZoneInfo zone,
        CancellationToken ct)
    {
        var (problem, production, venue) = await FindPlace(db, request.ProductionId, request.VenueId, ct);
        if (problem is not null || venue is null || isCancelled) return (problem, production);
        return (await Clash(db, eventId, request.VenueId!.Value, venue, details.StartsAt, details.EndsAt, zone, ct), production);
    }

    /// <summary>The names of the production and the venue, which is null when it is not decided.</summary>
    internal static async Task<(ProblemHttpResult? Problem, string Production, string? Venue)> FindPlace(
        AppDbContext db, Guid productionId, Guid? venueId, CancellationToken ct)
    {
        var production = await db.Productions.Where(p => p.Id == productionId).Select(p => p.Title).SingleOrDefaultAsync(ct);
        if (production is null)
            return (TypedResults.Problem("This production no longer exists.", statusCode: 404), "", null);
        if (venueId is null) return (null, production, null);

        var venue = await db.Venues.Where(v => v.Id == venueId).Select(v => v.Name).SingleOrDefaultAsync(ct);
        return (venue is null ? TypedResults.Problem("This venue no longer exists.", statusCode: 404) : null, production, venue);
    }

    /// <summary>Needs the organization lock. The database has the last word on overlaps; this explains them.</summary>
    private static async Task<ProblemHttpResult?> Clash(
        AppDbContext db, Guid? eventId, Guid venueId, string venue, DateTimeOffset startsAt, DateTimeOffset endsAt,
        TimeZoneInfo zone, CancellationToken ct)
    {
        var clashes = await Clashes(db, eventId, venueId, venue, [(startsAt, endsAt)], zone, ct);
        return clashes[0] is { } clash ? TypedResults.Problem(clash, statusCode: 409) : null;
    }

    /// <summary>What already holds the venue at each of these times, or null where it is free.</summary>
    internal static async Task<List<string?>> Clashes(
        AppDbContext db, Guid? eventId, Guid venueId, string venue,
        IReadOnlyList<(DateTimeOffset StartsAt, DateTimeOffset EndsAt)> times, TimeZoneInfo zone, CancellationToken ct)
    {
        var (earliest, latest) = (times.Min(t => t.StartsAt), times.Max(t => t.EndsAt));
        var booked = await db.ScheduledEvents
            .Where(e => e.VenueId == venueId && !e.IsCancelled && e.Id != eventId
                && e.StartsAt < latest && e.EndsAt > earliest)
            .OrderBy(e => e.StartsAt)
            .Join(db.Productions, e => e.ProductionId, p => p.Id, (e, p) => new { e.StartsAt, e.EndsAt, p.Title })
            .ToListAsync(ct);

        return times.Select(time =>
        {
            if (booked.FirstOrDefault(b => b.StartsAt < time.EndsAt && b.EndsAt > time.StartsAt) is not { } clash) return null;
            var (start, end) = (WallClock.FromMoment(clash.StartsAt, zone), WallClock.FromMoment(clash.EndsAt, zone));
            return $"{venue} is already booked {Time(start)} to {Time(end)} on {start.ToString("d MMM", CultureInfo.InvariantCulture)} for {clash.Title}.";
        }).ToList();
    }

    internal static ProblemHttpResult Gone() => TypedResults.Problem("This event no longer exists.", statusCode: 404);

    private static string Time(DateTime time) => time.ToString("h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant();

    internal static void Apply(EventRequest request, Details details, ScheduledEvent scheduled)
    {
        (scheduled.ProductionId, scheduled.Type, scheduled.VenueId) = (request.ProductionId, request.Type, request.VenueId);
        (scheduled.Title, scheduled.StartsAt, scheduled.EndsAt) = (details.Title, details.StartsAt, details.EndsAt);
        scheduled.Note = ContactDetails.CleanNote(request.Note);
    }

    internal static void Record(
        AppDbContext db, ClaimsPrincipal user, ActivityAction action, ScheduledEvent scheduled, string production, TimeZoneInfo zone) =>
        db.Record(user.UserId(), action, productionTitle: production, eventType: scheduled.Type,
            eventDate: DateOnly.FromDateTime(WallClock.FromMoment(scheduled.StartsAt, zone)));

    internal static async Task<TimeZoneInfo> Zone(AppDbContext db, CancellationToken ct) =>
        TimeZoneInfo.FindSystemTimeZoneById(await db.Organizations.Select(o => o.TimeZone).SingleAsync(ct));

    internal static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
