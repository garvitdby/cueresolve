namespace CueResolve.Domain.Scripts;

/// <summary>Reads a play typed in a word processor. Hindi has no capitals, so names are told by where and how often they stand.</summary>
internal static class PlainText
{
    private const int MaxBracketLines = 10;
    private const int LabelsThatSettleIt = 5;

    /// <summary>A name before its speech on the same line, as in "राम : चलो।".</summary>
    /// <param name="IsTight">Nothing separates the colon from the words around it, so it may be part of a word.</param>
    private record Label(string Name, string? How, string Rest, bool IsSure = false, bool IsTight = false);

    // Words often typed with a colon in place of the letter visarga, as in दु:ख.
    private static readonly HashSet<string> BeforeVisarga = ["दु", "नि", "अंत", "अन्त", "प्रात", "पुन", "अत", "प्राय", "स्वत", "क्रमश"];

    public static void Read(string text, ScriptLines script)
    {
        var lines = ScriptReader.Split(text);
        // Pasted from a word processor, every line can be followed by a blank one, which then means nothing.
        // A title page may still have a few lines together.
        var neighbours = lines.Zip(lines.Skip(1)).Count(pair => pair.First.Length > 0 && pair.Second.Length > 0);
        if (neighbours * 10 < lines.Count(line => line.Length > 0)) lines.RemoveAll(line => line.Length == 0);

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
            else if (ScriptHeading.TryRead(line, out var kind))
            {
                script.EndSpeech();
                script.Add(kind, line);
                bracketLines = 0;
            }
            else if (labels[i] is { } label && labelNames.Contains(label.Name))
            {
                script.StartSpeech(label.Name, label.How);
                if (label.Rest.Length > 0) script.Say(label.Rest);
                bracketLines = 0;
            }
            else if (SpeakerName.Split(line) is var (name, how, rest) && aloneNames.Contains(name))
            {
                script.StartSpeech(name, how);
                if (rest.Length > 0) script.Say(rest);
                bracketLines = 0;
            }
            // Checked after names and headings, because a closing bracket is easily forgotten.
            else if (bracketLines > 0)
            {
                script.Add(ScriptLineKind.Direction, line);
                bracketLines = Closes(line) ? 0 : bracketLines - 1;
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
            .Where(g => g.Count(l => !l.IsTight) is var loose && (loose > 1 || g.Any(l => l.IsSure && !l.IsTight) || g.Count() > 2))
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
            var (name, _, rest) = SpeakerName.Split(lines[i]);
            if (rest.Length > 0 || !SpeakerName.IsPossible(name) || !script.IsAllowed(name)) continue;
            // "Yes." comes back as often as a name does.
            if (lines[i].EndsWith('.') && !SpeakerName.IsInCapitals(name)) continue;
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
        // What stands in brackets right after the name may hold a colon or a dash itself.
        var open = searched.IndexOf('(');
        var from = open > 0 && !HasMark(searched[..open]) && searched.IndexOf(')', open) is var close and > 0 ? close : 0;

        var colon = Colon(searched, from);
        // Some type the Hindi letter visarga, which looks like a colon.
        var visarga = searched.IndexOf(" ः", from, StringComparison.Ordinal);
        if (visarga >= 0 && (colon < 0 || visarga < colon)) colon = visarga + 1;
        if (colon > 0 && !line[(colon + 1)..].StartsWith("//") && At(colon) is { } label)
        {
            var isTight = colon + 1 < line.Length && line[colon + 1] != ' ' && line[colon - 1] is not (' ' or ')' or ']');
            if (isTight && BeforeVisarga.Contains(label.Name[(label.Name.LastIndexOf(' ') + 1)..])) return null;
            return label with { IsSure = SpeakerName.Words(label.Name) <= 3, IsTight = isTight };
        }

        for (var i = Math.Max(from, 1); i < searched.Length; i++)
            if (searched[i] is '–' or '—' || (searched[i] == '-' && (i + 1 == line.Length || line[i + 1] == ' ')))
                return At(i) is { } dashed && SpeakerName.Words(dashed.Name) <= 3 ? dashed : null;

        var stop = searched.IndexOf(". ", from, StringComparison.Ordinal);
        while (stop > 0 && SpeakerName.EndsInTitle(searched[..stop])) stop = searched.IndexOf(". ", stop + 1, StringComparison.Ordinal);
        return stop > 0 && At(stop) is { } stopped && SpeakerName.IsInCapitals(stopped.Name) ? stopped : null;

        Label? At(int index)
        {
            var (name, how, rest) = SpeakerName.Split(line[..index]);
            return rest.Length == 0 && SpeakerName.IsPossible(name) ? new(name, how, line[(index + 1)..].TrimStart('-', '–', '—', ' ')) : null;
        }
    }

    private static bool HasMark(string text) =>
        text.IndexOfAny([':', '：', '–', '—']) >= 0 || text.Contains(" ः") || text.Contains("- ") || text.Contains(". ");

    /// <summary>The first colon that is not part of a time, as in 10:30.</summary>
    private static int Colon(string text, int from)
    {
        var colon = text.IndexOfAny([':', '：'], from);
        while (colon > 0 && colon + 1 < text.Length && char.IsDigit(text[colon - 1]) && char.IsDigit(text[colon + 1]))
            colon = text.IndexOfAny([':', '：'], colon + 1);
        return colon;
    }
}
