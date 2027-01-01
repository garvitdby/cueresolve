using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Api.Security;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Domain.Scheduling;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Scheduling;

/// <summary>
/// Anyone with a link can read this. Phones, emails, conflicts, reasons and answers must never be added.
/// Times are what a clock shows in the organization's time zone.
/// </summary>
public record CallSheetResponse(
    Guid OrganizationId, string OrganizationName, Guid EventId, string ProductionTitle, EventType Type, string? Title,
    DateTime StartsAt, DateTime EndsAt, string? VenueName, string? VenueAddress, string? Note, bool IsCancelled,
    IReadOnlyList<CallSheetSceneResponse> Scenes, IReadOnlyList<CallSheetPersonResponse> People);

/// <param name="StartsAt">Null without a time of its own.</param>
public record CallSheetSceneResponse(string? Act, string Title, DateTime? StartsAt);

/// <param name="Characters">Who they play.</param>
/// <param name="Departments">Where they work in the production.</param>
public record CallSheetPersonResponse(
    string Name, DateTime StartsAt, IReadOnlyList<CallSheetCharacterResponse> Characters, IReadOnlyList<Department> Departments);

public record CallSheetCharacterResponse(string Name, CastingPart Part);

/// <param name="Links">The ids of the links that work now. Null for members who do not manage the schedule.</param>
public record EventCallSheetResponse(CallSheetResponse Sheet, EventResponse Event, IReadOnlyList<Guid>? Links);

public record CallSheetTokenRequest([Required, MaxLength(100)] string Token);

/// <param name="Token">Shown this once; only its hash is stored.</param>
public record CreatedCallSheetLinkResponse(Guid Id, string Token);

/// <param name="Reply">Null takes the answer back.</param>
/// <param name="StartsAt">When the page said the person is called. Like the end and the venue, it shows what was agreed to.</param>
public record CallReplyRequest(CallReply? Reply, DateTime StartsAt, DateTime EndsAt, Guid? VenueId);

public static class CallSheetEndpoints
{
    /// <summary>For one event.</summary>
    public const int MaxLinks = 20;

    /// <summary>For every member.</summary>
    public static void MapCallSheetEndpoints(this IEndpointRouteBuilder events)
    {
        events.MapGet("/{eventId:guid}/call-sheet", Get).WithName("GetCallSheet");
        events.MapPut("/{eventId:guid}/my-reply", ReplyOwn).WithName("ReplyToCall")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    public static void MapCallSheetManagement(this IEndpointRouteBuilder managed)
    {
        managed.MapPut("/{eventId:guid}/calls/{contactId:guid}/reply", ReplyFor).WithName("SetCallReply")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPost("/{eventId:guid}/call-sheet/links", Share).WithName("ShareCallSheet")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{eventId:guid}/call-sheet/links", StopSharing).WithName("StopSharingCallSheet")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>For anyone who has a link. The token travels in the body to stay out of URL logs.</summary>
    public static void MapSharedCallSheet(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/call-sheet", Open).AllowAnonymous().RequireRateLimiting(RateLimits.CallSheets).WithName("OpenCallSheet");

    private static async Task<Results<Ok<EventCallSheetResponse>, NotFound>> Get(
        Guid eventId, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var zone = await EventEndpoints.Zone(db, ct);
        var found = (await EventEndpoints.Read(db, db.ScheduledEvents.Where(e => e.Id == eventId), zone, user, tenant, ct)).SingleOrDefault();
        if (found is null || await Read(db, eventId, zone, ct) is not { } sheet) return TypedResults.NotFound();
        var links = tenant.Role?.CanManageSchedule() == true
            ? await Working(db).Where(l => l.EventId == eventId).Select(l => l.Id).ToListAsync(ct) : null;
        return TypedResults.Ok(new EventCallSheetResponse(sheet, found, links));
    }

    private static async Task<Results<Ok<CallSheetResponse>, NotFound>> Open(
        CallSheetTokenRequest request, HttpResponse response, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        response.Headers.CacheControl = "private, no-store";
        response.Headers["X-Robots-Tag"] = "noindex";

        var hash = LinkToken.Hash(request.Token);
        var link = await db.CallSheetLinks.IgnoreQueryFilters([AppDbContext.TenantFilter]).AsNoTracking()
            .SingleOrDefaultAsync(l => l.TokenHash == hash, ct);
        if (link is null) return TypedResults.NotFound();

        tenant.Enter(link.OrganizationId);
        if (!await Working(db).AnyAsync(l => l.Id == link.Id, ct)) return TypedResults.NotFound();
        return await Read(db, link.EventId, await EventEndpoints.Zone(db, ct), ct) is { } sheet
            ? TypedResults.Ok(sheet) : TypedResults.NotFound();
    }

    private static IQueryable<CallSheetLink> Working(AppDbContext db)
    {
        // Worked out from the event, so the links follow it to another date.
        var oldest = DateTimeOffset.UtcNow - CallSheetLink.WorksAfterEnd;
        return db.CallSheetLinks.Where(l => db.ScheduledEvents.Any(e => e.Id == l.EventId && e.EndsAt > oldest));
    }

    private static async Task<CallSheetResponse?> Read(AppDbContext db, Guid eventId, TimeZoneInfo zone, CancellationToken ct)
    {
        var found = await (
            from e in db.ScheduledEvents
            where e.Id == eventId
            join p in db.Productions on e.ProductionId equals p.Id
            join v in db.Venues on e.VenueId equals v.Id into venues
            from v in venues.DefaultIfEmpty()
            select new { Event = e, Production = p.Title, Venue = v == null ? null : v.Name, Address = v == null ? null : v.Address })
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (found is null) return null;

        var scheduled = found.Event;
        var organization = await db.Organizations.Select(o => new { o.Id, o.Name }).SingleAsync(ct);
        var called = await (
            from call in db.EventCalls
            where call.EventId == eventId
            join c in db.Contacts on call.ContactId equals c.Id
            select new { c.Id, c.Name, call.CallOffset }).ToListAsync(ct);
        var characters = (await (
            from casting in db.Castings
            join character in db.Characters on casting.CharacterId equals character.Id
            where character.ProductionId == scheduled.ProductionId
                && db.EventCalls.Any(call => call.EventId == eventId && call.ContactId == casting.ContactId)
            select new { casting.ContactId, character.Name, casting.Part }).ToListAsync(ct)).ToLookup(c => c.ContactId);
        var departments = (await db.ProductionMembers
            .Where(m => m.ProductionId == scheduled.ProductionId && db.EventCalls.Any(call => call.EventId == eventId && call.ContactId == m.ContactId))
            .Select(m => new { m.ContactId, m.Department }).ToListAsync(ct)).ToLookup(m => m.ContactId, m => m.Department);
        var scenes = (await EventScenes.Read(db, [scheduled], zone, ct))[eventId];

        return new CallSheetResponse(
            organization.Id, organization.Name, eventId, found.Production, scheduled.Type, scheduled.Title,
            WallClock.FromMoment(scheduled.StartsAt, zone), WallClock.FromMoment(scheduled.EndsAt, zone),
            found.Venue, found.Address, scheduled.Note, scheduled.IsCancelled,
            scenes.Select(s => new CallSheetSceneResponse(s.Act, s.Title, s.StartsAt)).ToList(),
            called.Select(c => new { c.Name, c.Id, StartsAt = EventCall.StartsAt(scheduled.StartsAt, c.CallOffset, zone) })
                .OrderBy(c => c.StartsAt).ThenBy(c => c.Name).ThenBy(c => c.Id)
                .Select(c => new CallSheetPersonResponse(c.Name, WallClock.FromMoment(c.StartsAt, zone),
                    characters[c.Id].OrderBy(x => x.Part).ThenBy(x => x.Name).Select(x => new CallSheetCharacterResponse(x.Name, x.Part)).ToList(),
                    departments[c.Id].Order().ToList()))
                .ToList());
    }

    private static Task<Results<NoContent, ProblemHttpResult>> ReplyOwn(
        Guid eventId, CallReplyRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var userId = user.UserId();
        return Reply(db, user, eventId, request, c => c.UserId == userId, true, ct);
    }

    /// <summary>For people without an account, or who answered in another way.</summary>
    private static Task<Results<NoContent, ProblemHttpResult>> ReplyFor(
        Guid eventId, Guid contactId, CallReplyRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        Reply(db, user, eventId, request, c => c.Id == contactId, false, ct);

    private static async Task<Results<NoContent, ProblemHttpResult>> Reply(
        AppDbContext db, ClaimsPrincipal user, Guid eventId, CallReplyRequest request,
        System.Linq.Expressions.Expression<Func<Domain.Contacts.Contact, bool>> who, bool isOwn, CancellationToken ct)
    {
        var problem = await Change(db, eventId, async (scheduled, production, zone) =>
        {
            var person = await db.Contacts.Where(who).Select(c => new { c.Id, c.Name }).SingleOrDefaultAsync(ct);
            var call = person is null ? null
                : await db.EventCalls.SingleOrDefaultAsync(c => c.EventId == eventId && c.ContactId == person.Id, ct);
            if (call is null)
                return TypedResults.Problem($"{(isOwn ? "You are" : "This person is")} not called to this event any more.", statusCode: 404);
            if (!EventEndpoints.AcceptsReplies(scheduled))
                return TypedResults.Problem(
                    scheduled.IsCancelled ? "This event was cancelled." : "This event is over.", statusCode: 409);
            if (request.VenueId != scheduled.VenueId || request.EndsAt != WallClock.FromMoment(scheduled.EndsAt, zone)
                || request.StartsAt != WallClock.FromMoment(EventCall.StartsAt(scheduled.StartsAt, call.CallOffset, zone), zone))
                return TypedResults.Problem("The time or place changed since you opened this. Look at it again, then answer.", statusCode: 409);
            if (call.Reply == request.Reply) return null;

            call.Answer(request.Reply, DateTimeOffset.UtcNow);
            // A whole cast answering would push everything else out of the log, and the sheet shows the answers.
            if (!isOwn) await db.RecordOncePerHour(user.UserId(), ActivityAction.CallAnswered, production, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<Ok<CreatedCallSheetLinkResponse>, ProblemHttpResult>> Share(
        Guid eventId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var token = LinkToken.New();
        var id = Guid.CreateVersion7();
        var problem = await Change(db, eventId, async (scheduled, production, zone) =>
        {
            if (scheduled.EndsAt + CallSheetLink.WorksAfterEnd <= DateTimeOffset.UtcNow)
                return TypedResults.Problem("This event is over, so a link to it would not work.", statusCode: 409);
            if (await db.CallSheetLinks.CountAsync(l => l.EventId == eventId, ct) >= MaxLinks)
                return TypedResults.Problem(
                    $"An event can have up to {MaxLinks} links. Use one you already sent, or stop sharing first.", statusCode: 409);
            db.Add(new CallSheetLink { Id = id, EventId = eventId, TokenHash = LinkToken.Hash(token), CreatedAt = DateTimeOffset.UtcNow });
            EventEndpoints.Record(db, user, ActivityAction.CallSheetShared, scheduled, production, zone);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(new CreatedCallSheetLinkResponse(id, token)) : problem;
    }

    /// <summary>Ends every link to the event's call sheet.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> StopSharing(
        Guid eventId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await Change(db, eventId, async (scheduled, production, zone) =>
        {
            var links = await db.CallSheetLinks.Where(l => l.EventId == eventId).ToListAsync(ct);
            if (links.Count == 0) return null;
            db.RemoveRange(links);
            EventEndpoints.Record(db, user, ActivityAction.CallSheetSharingStopped, scheduled, production, zone);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <param name="work">Gets the event, the production's title and the time zone.</param>
    internal static async Task<ProblemHttpResult?> Change(
        AppDbContext db, Guid eventId, Func<ScheduledEvent, string, TimeZoneInfo, Task<ProblemHttpResult?>> work, CancellationToken ct)
    {
        var zone = await EventEndpoints.Zone(db, ct);
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var scheduled = await db.ScheduledEvents.SingleOrDefaultAsync(e => e.Id == eventId, ct);
            problem = scheduled is null ? EventEndpoints.Gone() : await work(
                scheduled, await db.Productions.Where(p => p.Id == scheduled.ProductionId).Select(p => p.Title).SingleAsync(ct), zone);
            if (problem is not null) return false;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem;
    }
}
