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
        var published = db.ScriptLines.Where(l => db.ScriptVersions.Any(v => v.Id == l.VersionId && v.Status == ScriptVersionStatus.Current));
        var scenes = await (
            from scene in db.EventScenes
            where ids.Contains(scene.EventId)
            select new { Scene = scene, IsPublished = published.Any(l => l.Id == scene.LineId) })
            .AsNoTracking().ToListAsync(ct);
        return scenes.OrderBy(s => s.Scene.StartOffset ?? 0).ThenBy(s => s.Scene.Position).ToLookup(s => s.Scene.EventId, s => new EventSceneResponse(
            s.Scene.Id, s.IsPublished ? s.Scene.LineId : null, s.Scene.Act, s.Scene.Title,
            s.Scene.StartOffset is { } offset ? WallClock.FromMoment(starts[s.Scene.EventId].AddMinutes(offset), zone) : null,
            s.Scene.StartOffset));
    }

    /// <summary>Needs the organization lock, and the event as it was before this request.</summary>
    internal static async Task<ProblemHttpResult?> Save(
        AppDbContext db, ScheduledEvent scheduled, EventRequest request, EventEndpoints.Details details, CancellationToken ct)
    {
        var current = await db.EventScenes.Where(s => s.EventId == scheduled.Id).ToListAsync(ct);
        // Another production has another script.
        var isSameScript = scheduled.ProductionId == request.ProductionId;
        var wanted = request.Scenes ?? (isSameScript ? null : []);
        var length = (details.EndsAt - details.StartsAt).TotalMinutes;
        var offsets = wanted?.Select(s => s.StartOffset) ?? current.Select(s => s.StartOffset);
        if (offsets.Any(o => o < 0 || o >= length)) return Problem("Every scene must start during the event.");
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

        var to = PlayScenes.Read(comparison.To).Where(s => s.HeadingId is not null).ToList();
        var order = to.Select((s, index) => (s.HeadingId!.Value, index)).ToDictionary(x => x.Value, x => x.index);
        var matches = PlayScenes.Match(PlayScenes.Read(comparison.From), to, comparison);
        foreach (var ofEvent in scenes.GroupBy(s => s.EventId))
        {
            var taken = new HashSet<Guid>();
            var lost = new List<EventScene>();
            foreach (var scene in ofEvent)
            {
                if (scene.LineId is { } id && (order.ContainsKey(id) ? id : matches.GetValueOrDefault(id)) is var line
                    && line != Guid.Empty && taken.Add(line)) Move(scene, to[order[line]]);
                else lost.Add(scene);
            }
            // Lost by an earlier version, this one may have them again.
            foreach (var scene in lost)
                if (to.Find(s => !taken.Contains(s.HeadingId!.Value) && Same(s.Act, scene.Act) && Same(s.Title, scene.Title)) is { } found)
                {
                    taken.Add(found.HeadingId!.Value);
                    Move(scene, found);
                }
            var position = 0;
            foreach (var scene in ofEvent.OrderBy(s => s.LineId is { } id && order.TryGetValue(id, out var index) ? index : int.MaxValue)
                .ThenBy(s => s.Position).ToList()) scene.Position = position++;
        }

        static void Move(EventScene scene, PlayScene to) => (scene.LineId, scene.Act, scene.Title) = (to.HeadingId, to.Act, to.Title!);
        static bool Same(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<List<PlayScene>> Published(AppDbContext db, Guid productionId, CancellationToken ct)
    {
        var version = await db.ScriptVersions.Where(v => v.ProductionId == productionId && v.Status == ScriptVersionStatus.Current)
            .Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct);
        return version is { } id ? PlayScenes.Read(await CastingEndpoints.SceneLines(db, id, ct)) : [];
    }

    private static ProblemHttpResult Problem(string detail) => TypedResults.Problem(detail, statusCode: 409);
}
