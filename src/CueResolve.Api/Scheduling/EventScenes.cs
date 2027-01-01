using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Scripts;
using CueResolve.Domain.Scheduling;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Scheduling;

/// <param name="LineId">The scene's heading in the published script. Null when it is not in there any more.</param>
/// <param name="StartsAt">What a clock shows. Null, like the offset in minutes from the event's start, without a time of its own.</param>
public record EventSceneResponse(Guid Id, Guid? LineId, string? Act, string Title, DateTime? StartsAt, int? StartOffset);

/// <param name="Id">Of one the event already has. It is kept even when the script has lost it.</param>
/// <param name="LineId">The heading, for a new one.</param>
public record EventSceneRequest(Guid? Id, Guid? LineId, int? StartOffset);

/// <summary>The scenes of the script that events are about.</summary>
public static class EventScenes
{
    public const int MaxScenes = 200;

    public static async Task<ILookup<Guid, EventSceneResponse>> Read(
        AppDbContext db, IReadOnlyCollection<ScheduledEvent> events, TimeZoneInfo zone, CancellationToken ct)
    {
        var starts = events.ToDictionary(e => e.Id, e => e.StartsAt);
        var ids = starts.Keys.ToList();
        var scenes = await db.EventScenes.AsNoTracking().Where(s => ids.Contains(s.EventId)).ToListAsync(ct);
        var headings = await Headings(db, scenes.Select(s => s.LineId).OfType<Guid>().Distinct().ToList(), ct);
        return scenes.OrderBy(s => s.StartOffset ?? 0).ThenBy(s => s.Position).ToLookup(s => s.EventId, s =>
        {
            var heading = s.LineId is { } id ? headings.GetValueOrDefault(id) : null;
            return new EventSceneResponse(
                s.Id, heading?.HeadingId, heading is null ? s.Act : heading.Act, heading?.Title ?? s.Title,
                s.StartOffset is { } offset ? WallClock.FromMoment(WallClock.Add(starts[s.EventId], offset, zone), zone) : null,
                s.StartOffset);
        });
    }

    /// <summary>What these headings say now, for those in a published script. They may have been corrected.</summary>
    private static async Task<Dictionary<Guid, PlayScene>> Headings(AppDbContext db, List<Guid> lineIds, CancellationToken ct)
    {
        if (lineIds.Count == 0) return [];
        var used = db.ScriptLines.Where(l => lineIds.Contains(l.Id)).Select(l => l.VersionId);
        var lines = await (
            from line in db.ScriptLines
            where used.Contains(line.VersionId) && (line.Kind == ScriptLineKind.Act || line.Kind == ScriptLineKind.Scene)
                && db.ScriptVersions.Any(v => v.Id == line.VersionId && v.Status == ScriptVersionStatus.Current)
            orderby line.VersionId, line.Position
            select new { line.Id, line.VersionId, line.Kind, line.Text }).ToListAsync(ct);

        var headings = new Dictionary<Guid, PlayScene>();
        foreach (var version in lines.GroupBy(l => l.VersionId))
        {
            string? act = null;
            foreach (var line in version)
            {
                if (line.Kind == ScriptLineKind.Act) act = line.Text;
                headings[line.Id] = new(line.Id, line.Kind == ScriptLineKind.Act ? null : act, line.Text, []);
            }
        }
        return headings;
    }

    /// <summary>Needs the organization lock, and the event as it was before this request.</summary>
    internal static async Task<ProblemHttpResult?> Save(
        AppDbContext db, ScheduledEvent scheduled, EventRequest request, EventEndpoints.Details details, TimeZoneInfo zone,
        CancellationToken ct)
    {
        var current = await db.EventScenes.Where(s => s.EventId == scheduled.Id).ToListAsync(ct);
        // Another production has another script.
        var isSameScript = scheduled.ProductionId == request.ProductionId;
        var wanted = request.Scenes ?? (isSameScript ? null : []);
        var offsets = wanted?.Select(s => s.StartOffset) ?? current.Select(s => s.StartOffset);
        if (offsets.Any(o => o is < 0 or >= 24 * 60 || (o is { } offset && WallClock.Add(details.StartsAt, offset, zone) >= details.EndsAt))) return Problem("Every scene must start during the event.");
        // What is over does not follow the script, so an event that is moved ahead has to catch up.
        var now = DateTimeOffset.UtcNow;
        if (isSameScript && scheduled.EndsAt <= now && details.EndsAt > now) await CatchUp(db, scheduled.ProductionId, current, ct);
        if (wanted is null) return null;
        if (wanted.Count > MaxScenes) return Problem($"An event can have up to {MaxScenes} scenes.");

        var inScript = wanted.Any(s => s.Id is null) ? await Published(db, request.ProductionId, ct) : [];
        var kept = new HashSet<EventScene>();
        var headings = new HashSet<Guid>();
        for (var position = 0; position < wanted.Count; position++)
        {
            var (id, lineId, offset) = wanted[position];
            var scene = id is null
                ? current.FirstOrDefault(s => isSameScript && lineId is not null && s.LineId == lineId)
                : current.SingleOrDefault(s => isSameScript && s.Id == id);
            if (scene is null)
            {
                // One that someone else took off meanwhile comes back only when the script still has it.
                if (id is not null && lineId is not null && inScript.Count == 0) inScript = await Published(db, request.ProductionId, ct);
                if (inScript.Find(s => s.HeadingId == lineId && lineId is not null) is not { } found)
                    return Problem("The script or the event’s scenes changed since you opened this. Close it and try again.");
                scene = new EventScene { EventId = scheduled.Id, Position = position, LineId = lineId, Act = found.Act, Title = found.Title! };
                db.Add(scene);
            }
            if (!kept.Add(scene) || (scene.LineId is { } heading && !headings.Add(heading))) return Problem("Choose each scene once.");
            (scene.Position, scene.StartOffset) = (position, offset);
        }
        db.RemoveRange(current.Where(s => !kept.Contains(s)));
        return null;
    }

    /// <summary>
    /// Moves the scenes of events that are not over to the version that is being published. One that is not found
    /// again stays as it is, so it is there when the older version returns.
    /// </summary>
    public static async Task Follow(AppDbContext db, Guid productionId, ScriptComparison comparison, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var events = db.ScheduledEvents.Where(e => e.ProductionId == productionId && e.EndsAt > now).Select(e => e.Id);
        var scenes = await db.EventScenes.Where(s => events.Contains(s.EventId)).OrderBy(s => s.Position).ToListAsync(ct);
        if (scenes.Count == 0) return;

        Move(scenes, comparison);
    }

    private static async Task CatchUp(AppDbContext db, Guid productionId, List<EventScene> scenes, CancellationToken ct)
    {
        if (await CurrentVersion(db, productionId, ct) is not { } current) return;
        var ids = scenes.Select(s => s.LineId).OfType<Guid>().ToList();
        var older = await db.ScriptLines.Where(l => ids.Contains(l.Id) && l.VersionId != current).Select(l => l.VersionId).Distinct().ToListAsync(ct);
        foreach (var version in older) Move(scenes, await ScriptEndpoints.Comparison(db, version, current, ct));
    }

    private static void Move(List<EventScene> scenes, ScriptComparison comparison)
    {
        var from = PlayScenes.Read(comparison.From);
        var known = from.Where(s => s.HeadingId is not null).ToDictionary(s => s.HeadingId!.Value);
        var to = PlayScenes.Read(comparison.To).Where(s => s.HeadingId is not null).ToList();
        var order = to.Select((s, index) => (s.HeadingId!.Value, index)).ToDictionary(x => x.Value, x => x.index);
        var matches = PlayScenes.Match(from, to, comparison);
        foreach (var ofEvent in scenes.GroupBy(s => s.EventId))
        {
            var taken = ofEvent.Select(s => s.LineId).OfType<Guid>().Where(order.ContainsKey).ToHashSet();
            var lost = new List<EventScene>();
            foreach (var scene in ofEvent)
            {
                if (scene.LineId is { } own && order.TryGetValue(own, out var index)) Set(scene, to[index]);
                else if (scene.LineId is { } id && known.TryGetValue(id, out var old))
                {
                    // Cut when it has no match. Another scene may have its number now, so its title says nothing.
                    Set(scene, old);
                    if (matches.TryGetValue(id, out var line) && taken.Add(line)) Set(scene, to[order[line]]);
                }
                else lost.Add(scene);
            }
            // Lost by an earlier version, this one may have them again.
            foreach (var scene in lost)
                if (to.Find(s => !taken.Contains(s.HeadingId!.Value) && !matches.ContainsValue(s.HeadingId!.Value)
                    && Same(s.Act, scene.Act) && Same(s.Title, scene.Title)) is { } found)
                {
                    taken.Add(found.HeadingId!.Value);
                    Set(scene, found);
                }
            var position = 0;
            foreach (var scene in ofEvent.OrderBy(s => s.LineId is { } id && order.TryGetValue(id, out var index) ? index : int.MaxValue)
                .ThenBy(s => s.Position).ToList()) scene.Position = position++;
        }

        static void Set(EventScene scene, PlayScene to) => (scene.LineId, scene.Act, scene.Title) = (to.HeadingId, to.Act, to.Title!);
        static bool Same(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
    }

    private static Task<Guid?> CurrentVersion(AppDbContext db, Guid productionId, CancellationToken ct) =>
        db.ScriptVersions.Where(v => v.ProductionId == productionId && v.Status == ScriptVersionStatus.Current)
            .Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct);

    private static async Task<List<PlayScene>> Published(AppDbContext db, Guid productionId, CancellationToken ct)
    {
        return await CurrentVersion(db, productionId, ct) is { } id ? PlayScenes.Read(await CastingEndpoints.SceneLines(db, id, ct)) : [];
    }

    private static ProblemHttpResult Problem(string detail) => TypedResults.Problem(detail, statusCode: 409);
}
