using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Activity;

/// <param name="Subject">The person or venue it was done to, if any.</param>
public record ActivityResponse(
    Guid Id, DateTimeOffset At, string Actor, ActivityAction Action, string? Subject, string? ProductionTitle,
    EventType? EventType, DateOnly? EventDate, OrganizationRole? PreviousRole, OrganizationRole? Role, int? Count);

public record ActivityPageResponse(IReadOnlyList<ActivityResponse> Entries, bool HasMore);

public static class ActivityEndpoints
{
    public const int PageSize = 20;

    public static void MapActivityEndpoints(this IEndpointRouteBuilder organization) =>
        organization.MapGet("/activity", List).WithName("ListActivity")
            .RequireAuthorization(OrganizationPolicies.ViewActivity);

    /// <param name="before">The last entry already shown; leave out for the newest.</param>
    private static async Task<ActivityPageResponse> List(Guid? before, AppDbContext db, CancellationToken ct)
    {
        var oldest = ActivityLog.OldestKept();
        var entries = await db.ActivityEntries
            .Where(e => e.At >= oldest && (before == null || e.Id < before))
            .OrderByDescending(e => e.Id)
            .Take(PageSize + 1)
            .Join(db.Users, e => e.ActorUserId, u => u.Id, (e, u) => new { Entry = e, u.DisplayName })
            .OrderByDescending(x => x.Entry.Id)
            .Select(x => new ActivityResponse(
                x.Entry.Id, x.Entry.At, x.DisplayName, x.Entry.Action, x.Entry.Subject, x.Entry.ProductionTitle,
                x.Entry.EventType, x.Entry.EventDate, x.Entry.PreviousRole, x.Entry.Role, x.Entry.Count))
            .ToListAsync(ct);
        return new ActivityPageResponse(entries.Take(PageSize).ToList(), entries.Count > PageSize);
    }
}
