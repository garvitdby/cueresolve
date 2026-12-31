using Microsoft.EntityFrameworkCore;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Activity;

public static class ActivityLog
{
    /// <summary>Adds an entry to the caller's own save, so the change and its record succeed or fail together.</summary>
    public static void Record(
        this AppDbContext db, Guid actor, ActivityAction action, string? subject = null,
        OrganizationRole? role = null, OrganizationRole? previousRole = null, int? count = null,
        string? productionTitle = null, EventType? eventType = null, DateOnly? eventDate = null) =>
        db.Add(new ActivityEntry
        {
            At = DateTimeOffset.UtcNow,
            ActorUserId = actor,
            Action = action,
            Subject = subject,
            ProductionTitle = productionTitle,
            EventType = eventType,
            EventDate = eventDate,
            Role = role,
            PreviousRole = previousRole,
            Count = count,
        });

    /// <summary>For work made of many small changes, which would push everything else out of the log. Once an hour for each person.</summary>
    public static async Task RecordOncePerHour(
        this AppDbContext db, Guid actor, ActivityAction action, string? productionTitle, CancellationToken ct)
    {
        var recently = DateTimeOffset.UtcNow.AddHours(-1);
        if (!await db.ActivityEntries.AnyAsync(
                e => e.ActorUserId == actor && e.Action == action && e.ProductionTitle == productionTitle && e.At > recently, ct))
            db.Record(actor, action, productionTitle: productionTitle);
    }

    public static DateTimeOffset OldestKept() => DateTimeOffset.UtcNow.AddYears(-ActivityEntry.YearsKept);

    /// <summary>Runs across every organization, when the API starts.</summary>
    public static Task<int> DeleteExpired(AppDbContext db, CancellationToken ct = default)
    {
        var oldest = OldestKept();
        return db.ActivityEntries.IgnoreQueryFilters([AppDbContext.TenantFilter])
            .Where(e => e.At < oldest).ExecuteDeleteAsync(ct);
    }
}
