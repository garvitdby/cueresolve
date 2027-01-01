namespace CueResolve.Domain.Scripts;

/// <param name="HeadingId">Null for speeches before the first heading.</param>
/// <param name="Act">The act heading above it.</param>
/// <param name="Speakers">In the order they first speak.</param>
public record PlayScene(Guid? HeadingId, string? Act, string? Title, IReadOnlyList<string> Speakers);

/// <summary>Finds the scenes in the lines of a script.</summary>
public static class PlayScenes
{
    /// <param name="lines">In order. Only the text of headings is used.</param>
    public static List<PlayScene> Read(IEnumerable<ScriptLine> lines)
    {
        var scenes = new List<(PlayScene Scene, List<string> Speakers)>();
        var isAct = false; // Whether the last one stands for a whole act.
        string? act = null;
        foreach (var line in lines)
        {
            switch (line.Kind)
            {
                case ScriptLineKind.Act:
                    act = line.Text;
                    Start(line.Id, null, line.Text);
                    isAct = true;
                    break;
                case ScriptLineKind.Scene:
                    // An act is a scene of its own only when people speak before its first scene, or it has none.
                    if (isAct && scenes[^1].Speakers.Count == 0) scenes.RemoveAt(scenes.Count - 1);
                    Start(line.Id, act, line.Text);
                    isAct = false;
                    break;
                case ScriptLineKind.Speech:
                    if (scenes.Count == 0) Start(null, null, null);
                    var speakers = scenes[^1].Speakers;
                    if (!speakers.Contains(line.Speaker!, Character.Names)) speakers.Add(line.Speaker!);
                    break;
            }
        }
        return scenes.Select(s => s.Scene).ToList();

        void Start(Guid? headingId, string? inAct, string? title)
        {
            var speakers = new List<string>();
            scenes.Add((new(headingId, inAct, title, speakers), speakers));
        }
    }

    /// <summary>The same scenes in a new version, by heading. Where a heading comes several times, the first is the first.</summary>
    /// <param name="comparison">Finds scenes whose heading was changed a little.</param>
    public static Dictionary<Guid, Guid> Match(IReadOnlyList<PlayScene> from, IReadOnlyList<PlayScene> to, ScriptComparison comparison)
    {
        var next = to.Where(s => s.HeadingId is not null).GroupBy(Key)
            .ToDictionary(g => g.Key, g => new Queue<Guid>(g.Select(s => s.HeadingId!.Value)));
        var matches = new Dictionary<Guid, Guid>();
        foreach (var scene in from)
            if (scene.HeadingId is { } id && next.TryGetValue(Key(scene), out var found) && found.TryDequeue(out var match))
                matches[id] = match;
        var left = to.Select(s => s.HeadingId).OfType<Guid>().Except(matches.Values).ToHashSet();
        foreach (var scene in from)
            if (scene.HeadingId is { } id && !matches.ContainsKey(id) && comparison.Find(id) is { } line && left.Remove(line.Id))
                matches[id] = line.Id;
        return matches;

        static (string?, string?) Key(PlayScene scene) => (scene.Act?.ToUpperInvariant(), scene.Title?.ToUpperInvariant());
    }
}
