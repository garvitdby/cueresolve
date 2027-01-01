using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Scheduling;

/// <summary>Both are null when the caller has no link.</summary>
public record CalendarFeedResponse(Guid? Id, DateTimeOffset? CreatedAt);

/// <param name="Token">Shown this once; only its hash is stored.</param>
public record CreatedCalendarFeedResponse(Guid Id, DateTimeOffset CreatedAt, string Token);

public static class CalendarFeedEndpoints
{
    public const int DaysBack = 30;
    private const int MaxEvents = 1000;

    /// <summary>For members, about their own link.</summary>
    public static void MapCalendarFeedEndpoints(this IEndpointRouteBuilder organization)
    {
        var feed = organization.MapGroup("/calendar-feed");
        feed.MapGet("", Get).WithName("GetCalendarFeed");
        feed.MapPost("", Create).WithName("CreateCalendarFeed");
        feed.MapDelete("", TurnOff).WithName("TurnOffCalendarFeed");
    }

    /// <summary>For calendar apps, which cannot sign in. The key is in the query, which the Worker's logs leave out.</summary>
    public static void MapCalendarFile(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/calendar.ics", Download).AllowAnonymous().ExcludeFromDescription();

    private static async Task<CalendarFeedResponse> Get(ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        await Own(db, user.UserId()).Select(f => new CalendarFeedResponse(f.Id, f.CreatedAt)).SingleOrDefaultAsync(ct)
        ?? new(null, null);

    /// <summary>Makes a link. One made earlier stops working.</summary>
    private static async Task<Results<Ok<CreatedCalendarFeedResponse>, NotFound>> Create(
        ClaimsPrincipal user, AppDbContext db, CalendarFeedCache cache, CancellationToken ct)
    {
        var userId = user.UserId();
        var token = LinkToken.New();
        CalendarFeed? feed = null;
        var created = await cache.ForgetAfter(ended => db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            // They may have been removed since the access check.
            var member = await db.OrganizationMembers.AsNoTracking().SingleOrDefaultAsync(m => m.UserId == userId, ct);
            if (member is null) return false;
            await Delete(db, userId, ended, ct);
            feed = new CalendarFeed { MemberId = member.Id, TokenHash = LinkToken.Hash(token), CreatedAt = DateTimeOffset.UtcNow };
            db.Add(feed);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct));
        return created
            ? TypedResults.Ok(new CreatedCalendarFeedResponse(feed!.Id, feed.CreatedAt, token))
            : TypedResults.NotFound();
    }

    private static async Task<NoContent> TurnOff(
        ClaimsPrincipal user, AppDbContext db, CalendarFeedCache cache, CancellationToken ct)
    {
        await cache.ForgetAfter(ended => db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            await Delete(db, user.UserId(), ended, ct);
            return true;
        }, ct));
        return TypedResults.NoContent();
    }

    private static async Task<Results<FileContentHttpResult, NotFound>> Download(
        string? key, HttpResponse response, AppDbContext db, TenantContext tenant, CalendarFeedCache cache, CancellationToken ct)
    {
        response.Headers.CacheControl = "private, no-store";
        response.Headers["X-Robots-Tag"] = "noindex";

        var hash = LinkToken.Hash(key ?? "");
        if (!cache.TryGet(hash, out var file))
        {
            file = await Read(db, tenant, hash, ct);
            cache.Keep(hash, file);
            // It may have been turned off while the file was being made, before there was a copy to forget.
            var stillWorks = false;
            try
            {
                stillWorks = file is not null && await ByHash(db, hash).AnyAsync(ct);
            }
            finally
            {
                if (file is not null && !stillWorks) cache.Forget(hash);
            }
            if (!stillWorks) file = null;
        }
        return file is null ? TypedResults.NotFound() : TypedResults.File(file, "text/calendar; charset=utf-8", "cueresolve.ics");
    }

    private static async Task<byte[]?> Read(AppDbContext db, TenantContext tenant, string hash, CancellationToken ct)
    {
        var feed = await ByHash(db, hash).AsNoTracking().SingleOrDefaultAsync(ct);
        if (feed is null) return null;

        tenant.Enter(feed.OrganizationId);
        var userId = await db.OrganizationMembers.Where(m => m.Id == feed.MemberId).Select(m => (Guid?)m.UserId).SingleOrDefaultAsync(ct);
        if (userId is null) return null;

        var now = DateTimeOffset.UtcNow;
        var oldest = now.AddDays(-DaysBack);
        var name = await db.Organizations.Select(o => o.Name).SingleAsync(ct);
        var zone = await EventEndpoints.Zone(db, ct);
        // Only what a call sheet needs. Other people, conflicts and reasons must never be added here.
        var rows = await (
            from e in EventEndpoints.CalledTo(db, userId.Value).Where(e => e.EndsAt > oldest)
            join p in db.Productions on e.ProductionId equals p.Id
            join v in db.Venues on e.VenueId equals v.Id into venues
            from v in venues.DefaultIfEmpty()
            orderby e.StartsAt, e.Id
            select new
            {
                e.Id,
                e.Type,
                e.Title,
                e.StartsAt,
                CallOffset = db.EventCalls.Where(call => call.EventId == e.Id
                    && db.Contacts.Any(c => c.Id == call.ContactId && c.UserId == userId)).Select(call => call.CallOffset).FirstOrDefault(),
                e.EndsAt,
                e.Note,
                e.IsCancelled,
                Production = p.Title,
                Venue = v == null ? null : v.Name,
                Address = v == null ? null : v.Address,
            }).Take(MaxEvents).ToListAsync(ct);

        var events = rows.Select(r => new CalendarFileEvent(
            r.Id, $"{r.Production}: {Name(r.Type)}{(r.Title is null ? "" : $" ({r.Title})")}", EventCall.StartsAt(r.StartsAt, r.CallOffset, zone), r.EndsAt,
            r.Venue is null ? null : r.Address is null ? r.Venue : $"{r.Venue}, {r.Address}", r.Note, r.IsCancelled));
        return Encoding.UTF8.GetBytes(CalendarFile.Write(name, events, now));
    }

    private static string Name(EventType type) => type switch
    {
        EventType.Rehearsal => "rehearsal",
        EventType.Performance => "performance",
        EventType.WorkCall => "work call",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    private static IQueryable<CalendarFeed> Own(AppDbContext db, Guid userId) =>
        db.CalendarFeeds.Where(f => db.OrganizationMembers.Any(m => m.Id == f.MemberId && m.UserId == userId));

    private static IQueryable<CalendarFeed> ByHash(AppDbContext db, string hash) =>
        db.CalendarFeeds.IgnoreQueryFilters([AppDbContext.TenantFilter]).Where(f => f.TokenHash == hash);

    private static async Task Delete(AppDbContext db, Guid userId, ISet<string> ended, CancellationToken ct)
    {
        var hash = await Own(db, userId).Select(f => f.TokenHash).SingleOrDefaultAsync(ct);
        if (hash is null) return;
        ended.Add(hash);
        await db.CalendarFeeds.Where(f => f.TokenHash == hash).ExecuteDeleteAsync(ct);
    }
}
