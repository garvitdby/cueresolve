using System.Globalization;
using System.Text;

namespace CueResolve.Domain.Scripts;

/// <param name="Before">Null when the line is new.</param>
/// <param name="After">Null when the line is gone.</param>
public record ScriptChange(ScriptLine? Before, ScriptLine? After);

/// <summary>Finds the lines of one version again in the next one, so what hangs on them can follow.</summary>
public class ScriptComparison
{
    /// <summary>Half of the words, counting both lines.</summary>
    private const double CloseEnough = 0.5;
    /// <summary>How far from its expected place a changed line is looked for.</summary>
    private const int MaxReach = 50;
    /// <summary>Long stretches without any equal line are searched less far, so entirely different scripts stay quick.</summary>
    private const int MaxSearches = 100_000;

    private readonly IReadOnlyList<ScriptLine> from;
    private readonly IReadOnlyList<ScriptLine> to;
    private readonly Dictionary<Guid, int> indexes;
    /// <summary>For every old line its index in the new version, or -1. Always rising, because the order is kept.</summary>
    private readonly int[] places;

    /// <param name="from">In order.</param>
    /// <param name="to">In order.</param>
    public ScriptComparison(IReadOnlyList<ScriptLine> from, IReadOnlyList<ScriptLine> to)
    {
        (this.from, this.to) = (from, to);
        indexes = from.Select((line, index) => (line.Id, index)).ToDictionary(l => l.Id, l => l.index);
        places = new int[from.Count];
        Array.Fill(places, -1);

        var (old, next) = (from.Select(l => Words(l.Text)).ToList(), to.Select(l => Words(l.Text)).ToList());
        MatchEqual(from.Select(Key).ToArray(), to.Select(Key).ToArray());
        // The same words from someone else, such as a speaker whose name is now spelled differently.
        MatchEqual(old.Select(w => string.Join(' ', w)).ToArray(), next.Select(w => string.Join(' ', w)).ToArray());
        MatchClose(old, next);
    }

    public IReadOnlyList<ScriptLine> From => from;

    public IReadOnlyList<ScriptLine> To => to;

    /// <summary>The same line in the new version, or null when it is gone or changed a lot.</summary>
    public ScriptLine? Find(Guid lineId) => places[indexes[lineId]] is var place and >= 0 ? to[place] : null;

    /// <summary>A copy of a cue for the new version. Without its line, it waits near where it was. The new version must have lines.</summary>
    public Cue Carry(Cue cue)
    {
        var index = indexes[cue.LineId];
        var line = Find(cue.LineId);
        var isLost = line is null || cue.LosesWord(from[index].Text, line.Text);
        line ??= Near(index);
        return new()
        {
            VersionId = line.VersionId,
            LineId = line.Id,
            Type = cue.Type,
            Number = cue.Number,
            Place = cue.Place,
            Word = cue.Word,
            StandbyNote = cue.StandbyNote,
            GoNote = cue.GoNote,
            LostLine = cue.LostLine ?? (isLost ? Cue.Describe(from[index]) : null),
        };
    }

    /// <summary>In the order of the script.</summary>
    public IEnumerable<ScriptChange> Changes()
    {
        var next = 0;
        for (var i = 0; i <= from.Count; i++)
        {
            if (i < from.Count && places[i] < 0)
            {
                yield return new(from[i], null);
                continue;
            }
            var place = i < from.Count ? places[i] : to.Count;
            for (; next < place; next++) yield return new(null, to[next]);
            if (i == from.Count) break;
            var (before, after) = (from[i], to[place]);
            if (before.Text != after.Text || before.Kind != after.Kind || before.Speaker != after.Speaker) yield return new(before, after);
            next++;
        }
    }

    private ScriptLine Near(int index)
    {
        for (var i = index; i >= 0; i--) if (places[i] >= 0) return to[places[i]];
        for (var i = index; i < places.Length; i++) if (places[i] >= 0) return to[places[i]];
        return to[0];
    }

    /// <summary>Stretches of lines without a match yet, between those that have one. The ends are not included.</summary>
    private List<Gap> Gaps()
    {
        var gaps = new List<Gap>();
        var (start, toStart) = (0, 0);
        for (var i = 0; i <= from.Count; i++)
        {
            if (i < from.Count && places[i] < 0) continue;
            var toEnd = i < from.Count ? places[i] : to.Count;
            if (i > start && toEnd > toStart) gaps.Add(new(start, i, toStart, toEnd));
            (start, toStart) = (i + 1, toEnd + 1);
        }
        return gaps;
    }

    private record struct Gap(int Start, int End, int ToStart, int ToEnd);

    /// <summary>
    /// Matches equal lines at both ends of a gap, then those that come only once in it, and goes on between them.
    /// Lines that come often, such as "Yes.", thereby stay with their neighbours.
    /// </summary>
    private void MatchEqual(string[] old, string[] next)
    {
        var gaps = new Stack<Gap>(Gaps());
        while (gaps.TryPop(out var gap))
        {
            var (start, end, toStart, toEnd) = gap;
            while (start < end && toStart < toEnd && old[start] == next[toStart]) places[start++] = toStart++;
            while (start < end && toStart < toEnd && old[end - 1] == next[toEnd - 1]) places[--end] = --toEnd;
            if (start == end || toStart == toEnd) continue;

            var unique = Unique(next, toStart, toEnd);
            var pairs = Unique(old, start, end).Where(l => unique.ContainsKey(l.Key))
                .Select(l => (Old: l.Value, New: unique[l.Key])).OrderBy(p => p.Old).ToList();
            foreach (var (oldIndex, newIndex) in LongestRising(pairs))
            {
                places[oldIndex] = newIndex;
                gaps.Push(new(start, oldIndex, toStart, newIndex));
                (start, toStart) = (oldIndex + 1, newIndex + 1);
            }
            // Without a match the gap is as it was, and trying again would find nothing.
            if (start > gap.Start && pairs.Count > 0) gaps.Push(new(start, end, toStart, toEnd));
        }
    }

    private static Dictionary<string, int> Unique(string[] keys, int start, int end)
    {
        var found = new Dictionary<string, int>();
        for (var i = start; i < end; i++) found[keys[i]] = found.ContainsKey(keys[i]) ? -1 : i;
        return found.Where(l => l.Value >= 0).ToDictionary(l => l.Key, l => l.Value);
    }

    /// <summary>The most pairs that are in the same order in both versions.</summary>
    private static List<(int Old, int New)> LongestRising(List<(int Old, int New)> pairs)
    {
        var ends = new List<int>(); // For each length, the pair with the lowest place that ends such a row.
        var previous = new int[pairs.Count];
        for (var i = 0; i < pairs.Count; i++)
        {
            var (low, high) = (0, ends.Count);
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (pairs[ends[middle]].New < pairs[i].New) low = middle + 1;
                else high = middle;
            }
            previous[i] = low > 0 ? ends[low - 1] : -1;
            if (low == ends.Count) ends.Add(i);
            else ends[low] = i;
        }
        var row = new List<(int, int)>();
        for (var i = ends.Count > 0 ? ends[^1] : -1; i >= 0; i = previous[i]) row.Add(pairs[i]);
        row.Reverse();
        return row;
    }

    /// <summary>Matches what is left by how many words two lines share, the closest first.</summary>
    private void MatchClose(List<string[]> old, List<string[]> next)
    {
        var ids = new Dictionary<string, int>();
        var (oldWords, newWords) = (old.Select(Ids).ToList(), next.Select(Ids).ToList());
        foreach (var gap in Gaps())
        {
            var pairs = new List<(int Old, int New, double Score, int Distance)>();
            var reach = Math.Clamp(MaxSearches / (gap.End - gap.Start), 1, MaxReach);
            for (var i = gap.Start; i < gap.End; i++)
            {
                var expected = gap.ToStart + (int)((long)(i - gap.Start) * (gap.ToEnd - gap.ToStart) / (gap.End - gap.Start));
                for (var j = Math.Max(gap.ToStart, expected - reach); j < Math.Min(gap.ToEnd, expected + reach + 1); j++)
                {
                    var score = Shared(oldWords[i], newWords[j]);
                    if (score < CloseEnough) continue;
                    if (from[i].Kind != to[j].Kind) score -= 0.1;
                    if (!Character.Names.Equals(from[i].Speaker, to[j].Speaker)) score -= 0.1;
                    if (score >= CloseEnough) pairs.Add((i, j, score, Math.Abs(j - expected)));
                }
            }
            var chosen = new SortedList<int, int>();
            foreach (var (i, j, _, _) in pairs.OrderByDescending(p => p.Score).ThenBy(p => p.Distance).ThenBy(p => p.Old))
            {
                var at = IndexAfter(chosen.Keys, i);
                if (at > 0 && (chosen.Keys[at - 1] == i || chosen.Values[at - 1] >= j)) continue;
                if (at < chosen.Count && chosen.Values[at] <= j) continue;
                chosen.Add(i, j);
            }
            foreach (var (i, j) in chosen) places[i] = j;
        }

        int[] Ids(string[] words)
        {
            var found = new int[words.Length];
            for (var i = 0; i < words.Length; i++)
            {
                if (!ids.TryGetValue(words[i], out found[i])) ids[words[i]] = found[i] = ids.Count;
            }
            Array.Sort(found);
            return found;
        }
    }

    /// <summary>How many of the keys are not above this one.</summary>
    private static int IndexAfter(IList<int> keys, int key)
    {
        var (low, high) = (0, keys.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (keys[middle] <= key) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    /// <summary>1 when two lines have the same words, 0 when they share none. Both are sorted.</summary>
    private static double Shared(int[] a, int[] b)
    {
        // Lengths this different cannot be close enough, whatever the words.
        if (2.0 * Math.Min(a.Length, b.Length) < CloseEnough * (a.Length + b.Length) || a.Length + b.Length == 0) return 0;
        var (i, j, shared) = (0, 0, 0);
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) (i, j, shared) = (i + 1, j + 1, shared + 1);
            else if (a[i] < b[j]) i++;
            else j++;
        }
        return 2.0 * shared / (a.Length + b.Length);
    }

    private static string Key(ScriptLine line) => $"{line.Kind}\n{line.Speaker?.ToUpperInvariant()}\n{string.Join(' ', Words(line.Text))}";

    /// <summary>Without capitals and punctuation, which people correct often. A line of nothing else, such as "...", is one word.</summary>
    private static string[] Words(string text)
    {
        var words = new StringBuilder(text.Length);
        // Hindi writes vowels as marks on the letter, so those belong to the word too.
        foreach (var c in text)
            words.Append(char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                ? char.ToLowerInvariant(c) : ' ');
        var found = words.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return found.Length > 0 ? found : [text];
    }
}
