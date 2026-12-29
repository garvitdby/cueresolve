using Microsoft.EntityFrameworkCore;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Scheduling;

public enum ConflictKind
{
    Unavailable,
    OtherEvent,
}

/// <summary>Why someone called to an event may not be able to come. Only for people who manage the schedule.</summary>
/// <param name="StartsAt">Clock times of the clash, or null when the person is away all day.</param>
/// <param name="IsOverridden">Whether the event's override reason was given for this one.</param>
public record ConflictResponse(
    Guid ContactId, string Name, ConflictKind Kind, DateTime? StartsAt, DateTime? EndsAt,
    string? ProductionTitle, EventType? EventType, bool IsOverridden = false)
{
    /// <summary>What an event remembers of a conflict someone chose to go ahead with.</summary>
    internal string Key() => $"{ContactId}|{Kind}|{StartsAt:s}|{EndsAt:s}";
}

/// <summary>Describes the refusal in OpenAPI. The conflicts are only there when a reason would get past it.</summary>
public record ConflictProblem(string? Detail, IReadOnlyList<ConflictResponse>? Conflicts);

public static class Conflicts
{
    public record Slot(Guid EventId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyCollection<Guid> ContactIds);

    /// <summary>The conflicts of each event by its ID. Before a save this needs the organization lock.</summary>
    public static async Task<ILookup<Guid, ConflictResponse>> Find(
        AppDbContext db, IReadOnlyList<Slot> slots, TimeZoneInfo zone, CancellationToken ct)
    {
        var people = slots.SelectMany(s => s.ContactIds).Distinct().ToList();
        if (people.Count == 0) return Array.Empty<ConflictResponse>().ToLookup(_ => Guid.Empty);

        var (earliest, latest) = (slots.Min(s => s.StartsAt), slots.Max(s => s.EndsAt));
        var firstDay = DateOnly.FromDateTime(WallClock.FromMoment(earliest, zone));
        var lastDay = DateOnly.FromDateTime(WallClock.FromMoment(latest, zone));

        var names = await db.Contacts.Where(c => people.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var away = (await db.Unavailabilities.AsNoTracking()
            .Where(u => people.Contains(u.ContactId) && u.FirstDay <= lastDay && (u.LastDay == null || u.LastDay >= firstDay))
            .ToListAsync(ct)).ToLookup(u => u.ContactId);
        var called = (await (
            from call in db.EventCalls
            where people.Contains(call.ContactId)
            join e in db.ScheduledEvents on call.EventId equals e.Id
            where !e.IsCancelled && e.StartsAt < latest && e.EndsAt > earliest
            join p in db.Productions on e.ProductionId equals p.Id
            orderby e.StartsAt, e.Id
            select new { call.ContactId, e.Id, e.StartsAt, e.EndsAt, e.Type, p.Title })
            .ToListAsync(ct)).ToLookup(c => c.ContactId);

        IEnumerable<ConflictResponse> Of(Slot slot, Guid person)
        {
            var (start, end) = (WallClock.FromMoment(slot.StartsAt, zone), WallClock.FromMoment(slot.EndsAt, zone));
            var clashing = away[person].Where(u => u.Overlapping(start, end).Any()).ToList();
            if (clashing.Any(u => u.IsAllDay))
                yield return new(person, names[person], ConflictKind.Unavailable, null, null, null, null);
            else
                foreach (var (awayFrom, awayTo) in clashing.SelectMany(u => u.Overlapping(start, end)).Distinct().Order())
                    yield return new(person, names[person], ConflictKind.Unavailable, awayFrom, awayTo, null, null);

            foreach (var other in called[person])
                if (other.Id != slot.EventId && other.StartsAt < slot.EndsAt && other.EndsAt > slot.StartsAt)
                    yield return new(person, names[person], ConflictKind.OtherEvent, WallClock.FromMoment(other.StartsAt, zone),
                        WallClock.FromMoment(other.EndsAt, zone), other.Title, other.Type);
        }

        return slots
            .SelectMany(slot => slot.ContactIds.Where(names.ContainsKey).OrderBy(id => names[id])
                .SelectMany(person => Of(slot, person), (_, conflict) => (slot.EventId, conflict)))
            .ToLookup(x => x.EventId, x => x.conflict);
    }

    /// <summary>Such as "Asha, Ravi and 2 more are not free at this time."</summary>
    public static string Summary(IEnumerable<ConflictResponse> conflicts)
    {
        var names = conflicts.DistinctBy(c => c.ContactId).Select(c => c.Name).ToList();
        if (names.Count == 1) return $"{names[0]} is not free at this time.";
        var shown = names.Count <= 3 ? names[..^1] : names[..2];
        var last = names.Count <= 3 ? names[^1] : $"{names.Count - 2} more";
        return $"{string.Join(", ", shown)} and {last} are not free at this time.";
    }
}
