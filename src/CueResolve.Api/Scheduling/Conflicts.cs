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
    /// <summary>When the other event starts for everyone, in the same clock times.</summary>
    internal DateTime? EventStartsAt { get; init; }

    /// <summary>
    /// What an event remembers of a conflict someone chose to go ahead with. It names the whole other event, so
    /// giving the person another call time there does not make it a new conflict.
    /// </summary>
    internal string Key() => $"{ContactId}|{Kind}|{EventStartsAt ?? StartsAt:s}|{EndsAt:s}";
}

/// <summary>Describes the refusal in OpenAPI. The conflicts are only there when a reason would get past it.</summary>
public record ConflictProblem(string? Detail, IReadOnlyList<ConflictResponse>? Conflicts);

public static class Conflicts
{
    /// <param name="StartsAt">When this person is called, which may not be when the event starts.</param>
    public record Person(Guid ContactId, DateTimeOffset StartsAt);

    public record Slot(Guid EventId, DateTimeOffset EndsAt, IReadOnlyCollection<Person> People)
    {
        /// <summary>Everyone is called for the start.</summary>
        public Slot(Guid eventId, DateTimeOffset startsAt, DateTimeOffset endsAt, IEnumerable<Guid> contactIds)
            : this(eventId, endsAt, contactIds.Select(id => new Person(id, startsAt)).ToList()) { }
    }

    /// <summary>The conflicts of each event by its ID. Before a save this needs the organization lock.</summary>
    public static async Task<ILookup<Guid, ConflictResponse>> Find(
        AppDbContext db, IReadOnlyList<Slot> slots, TimeZoneInfo zone, CancellationToken ct)
    {
        var people = slots.SelectMany(s => s.People).Select(p => p.ContactId).Distinct().ToList();
        if (people.Count == 0) return Array.Empty<ConflictResponse>().ToLookup(_ => Guid.Empty);

        var (earliest, latest) = (slots.SelectMany(s => s.People).Min(p => p.StartsAt), slots.Max(s => s.EndsAt));
        var firstDay = DateOnly.FromDateTime(WallClock.FromMoment(earliest, zone));
        var lastDay = DateOnly.FromDateTime(WallClock.FromMoment(latest, zone));

        var names = await db.Contacts.Where(c => people.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var away = (await db.Unavailabilities.AsNoTracking()
            .Where(u => people.Contains(u.ContactId) && u.FirstDay <= lastDay && (u.LastDay == null || u.LastDay >= firstDay))
            .ToListAsync(ct)).ToLookup(u => u.ContactId);
        // An event that starts later may still call someone before this one ends.
        var latestStart = latest.AddMinutes(EventCall.MaxMinutesEarly + 60); // The clocks can change in between.
        var called = (await (
            from call in db.EventCalls
            where people.Contains(call.ContactId)
            join e in db.ScheduledEvents on call.EventId equals e.Id
            where !e.IsCancelled && e.StartsAt < latestStart && e.EndsAt > earliest
            join p in db.Productions on e.ProductionId equals p.Id
            orderby e.StartsAt, e.Id
            select new { call.ContactId, e.Id, e.StartsAt, call.CallOffset, e.EndsAt, e.Type, p.Title })
            .ToListAsync(ct))
            .Select(c => new { c.ContactId, c.Id, EventStartsAt = c.StartsAt, StartsAt = EventCall.StartsAt(c.StartsAt, c.CallOffset, zone), c.EndsAt, c.Type, c.Title })
            .ToLookup(c => c.ContactId);

        IEnumerable<ConflictResponse> Of(Slot slot, Guid person, DateTimeOffset startsAt)
        {
            var (start, end) = (WallClock.FromMoment(startsAt, zone), WallClock.FromMoment(slot.EndsAt, zone));
            var clashing = away[person].Where(u => u.Overlapping(start, end).Any()).ToList();
            if (clashing.Any(u => u.IsAllDay))
                yield return new(person, names[person], ConflictKind.Unavailable, null, null, null, null);
            else
                foreach (var (awayFrom, awayTo) in clashing.SelectMany(u => u.Overlapping(start, end)).Distinct().Order())
                    yield return new(person, names[person], ConflictKind.Unavailable, awayFrom, awayTo, null, null);

            foreach (var other in called[person])
                if (other.Id != slot.EventId && other.StartsAt < slot.EndsAt && other.EndsAt > startsAt)
                    yield return new(person, names[person], ConflictKind.OtherEvent, WallClock.FromMoment(other.StartsAt, zone),
                        WallClock.FromMoment(other.EndsAt, zone), other.Title, other.Type)
                    { EventStartsAt = WallClock.FromMoment(other.EventStartsAt, zone) };
        }

        return slots
            .SelectMany(slot => slot.People.Where(p => names.ContainsKey(p.ContactId)).OrderBy(p => names[p.ContactId])
                .SelectMany(person => Of(slot, person.ContactId, person.StartsAt), (_, conflict) => (slot.EventId, conflict)))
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
