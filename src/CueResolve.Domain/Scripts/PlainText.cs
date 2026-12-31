namespace CueResolve.Domain.Scripts;

/// <summary>Reads a play typed in a word processor. Hindi has no capitals, so names are told by where and how often they stand.</summary>
internal static class PlainText
{
    private const int MaxBracketLines = 10;
    private const int LabelsThatSettleIt = 5;

    /// <summary>A name before its speech on the same line, as in "राम : चलो।".</summary>
    private record Label(string Name, string? How, string Rest, bool IsSure);

    public static void Read(string text, ScriptLines script)
    {
        var lines = ScriptReader.Split(text);
        // Pasted from a word processor, every line can be followed by a blank one, which then means nothing.
        var hasNeighbours = lines.Zip(lines.Skip(1)).Any(pair => pair.First.Length > 0 && pair.Second.Length > 0);
        if (!hasNeighbours) lines.RemoveAll(line => line.Length == 0);

        var labels = lines.Select(ReadLabel).ToList();
        var labelNames = LabelNames(labels, script);
        var aloneNames = AloneNames(lines, labels, labelNames, script);

        var bracketLines = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Length == 0)
            {
                script.EndSpeech();
                bracketLines = 0;
            }
            else if (bracketLines > 0)
            {
                script.Add(ScriptLineKind.Direction, line);
                bracketLines = Closes(line) ? 0 : bracketLines - 1;
            }
            else if (ScriptHeading.TryRead(line, out var kind))
            {
                script.EndSpeech();
                script.Add(kind, line);
            }
            else if (labels[i] is { } label && labelNames.Contains(label.Name))
            {
                script.StartSpeech(label.Name, label.How);
                if (label.Rest.Length > 0) script.Say(label.Rest);
            }
            else if (SpeakerName.Split(line) is var (name, how) && aloneNames.Contains(name) && (how is null || line.TrimEnd('.', ':')[^1] is ')' or ']'))
            {
                script.StartSpeech(name, how);
            }
            else if (line[0] is '(' or '[')
            {
                if (Closes(line) && line[^1] is not (')' or ']' or '.' or '।') && script.IsInSpeech) script.Say(line);
                else script.Add(ScriptLineKind.Direction, line);
                if (!Closes(line)) bracketLines = MaxBracketLines;
            }
            else if (script.IsInSpeech && !StageWords.StartWith(line)) script.Say(line);
            else script.Add(ScriptLineKind.Direction, line);
        }
        script.EndSpeech();
    }

    private static bool Closes(string line) => line.IndexOfAny([')', ']']) >= 0;

    private static HashSet<string> LabelNames(List<Label?> labels, ScriptLines script) =>
        labels.OfType<Label>().Where(l => script.IsAllowed(l.Name)).GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 || g.First().IsSure)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Names on a line of their own, above the speech.</summary>
    private static HashSet<string> AloneNames(List<string> lines, List<Label?> labels, HashSet<string> labelNames, ScriptLines script)
    {
        // Most scripts keep to one way. Then a short line on its own is not a name.
        if (labels.Count(l => l is not null && labelNames.Contains(l.Name)) >= LabelsThatSettleIt) return labelNames;

        var counts = new Dictionary<string, (int AfterBlank, int Any, bool Capitals)>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i + 1 < lines.Count; i++)
        {
            if (lines[i].Length == 0 || lines[i + 1].Length == 0) continue;
            var (name, _) = SpeakerName.Split(lines[i]);
            if (!SpeakerName.IsPossible(name) || !script.IsAllowed(name)) continue;
            var count = counts.GetValueOrDefault(name);
            var isAfterBlank = i == 0 || lines[i - 1].Length == 0;
            counts[name] = (count.AfterBlank + (isAfterBlank ? 1 : 0), count.Any + 1, count.Capitals || SpeakerName.IsInCapitals(name));
        }
        return counts.Where(c => c.Value.Capitals ? c.Value.AfterBlank > 0 || c.Value.Any > 1 : c.Value.AfterBlank > 1 || c.Value.Any > 2)
            .Select(c => c.Key).Concat(labelNames).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static Label? ReadLabel(string line)
    {
        var searched = line[..Math.Min(line.Length, 2 * ScriptLine.SpeakerMaxLength)];
        // What stands in brackets after the name may hold a colon or a dash itself.
        var open = searched.IndexOf('(');
        var from = open > 0 && searched.IndexOf(')', open) is var close and > 0 ? close : 0;

        // Some type the Hindi letter visarga, which looks like a colon.
        var colon = searched.IndexOfAny([':', '：'], from);
        var visarga = searched.IndexOf(" ः", from, StringComparison.Ordinal);
        if (visarga >= 0 && (colon < 0 || visarga < colon)) colon = visarga + 1;
        if (colon > 0 && !line[(colon + 1)..].StartsWith("//") && At(colon) is { } sure)
            return sure with { IsSure = SpeakerName.Words(sure.Name) <= 3 };

        for (var i = Math.Max(from, 1); i < searched.Length; i++)
            if (searched[i] is '–' or '—' || (searched[i] == '-' && (i + 1 == line.Length || line[i + 1] == ' ')))
                return At(i) is { } dashed && SpeakerName.Words(dashed.Name) <= 3 ? dashed : null;

        var stop = searched.IndexOf(". ", from, StringComparison.Ordinal);
        return stop > 0 && At(stop) is { } stopped && SpeakerName.IsInCapitals(stopped.Name) ? stopped : null;

        Label? At(int index)
        {
            var (name, how) = SpeakerName.Split(line[..index]);
            return SpeakerName.IsPossible(name) ? new(name, how, line[(index + 1)..].TrimStart('-', '–', '—', ' '), false) : null;
        }
    }
}
