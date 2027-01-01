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
    private readonly bool[] isTaken;
    private readonly List<string[]> oldWords;
    private readonly List<string[]> newWords;

    /// <param name="from">In order.</param>
    /// <param name="to">In order.</param>
    public ScriptComparison(IReadOnlyList<ScriptLine> from, IReadOnlyList<ScriptLine> to)
    {
        (this.from, this.to) = (from, to);
        indexes = from.Select((line, index) => (line.Id, index)).ToDictionary(l => l.Id, l => l.index);
        places = new int[from.Count];
        Array.Fill(places, -1);

        oldWords = from.Select(l => Words(l.Text)).ToList();
        newWords = to.Select(l => Words(l.Text)).ToList();
        // Headings come after the lines below them, because a new scene gives all later ones another number.
        MatchEqual(l => IsHeading(l) ? null : Key(l));
        // The same words from someone else, such as a speaker whose name is now spelled differently.
        MatchEqual(l => IsHeading(l) ? null : string.Join(' ', Words(l.Text)));
        MatchHeadings();
        MatchClose();
        MatchHeadings();
        // Scenes without lines, or with none that stayed.
        MatchEqual(l => IsHeading(l) ? Key(l) : null);

        isTaken = new bool[to.Count];
        foreach (var place in places) if (place >= 0) isTaken[place] = true;
    }

    public IReadOnlyList<ScriptLine> From => from;

    public IReadOnlyList<ScriptLine> To => to;

    /// <summary>The same line in the new version, or null when it is gone or changed a lot.</summary>
    public ScriptLine? Find(Guid lineId) => places[indexes[lineId]] is var place and >= 0 ? to[place] : null;

    /// <summary>A copy of a cue for the new version. Without its line, it waits near where it was. The new version must have lines.</summary>
    public Cue Carry(Cue cue)
    {
        var index = indexes[cue.LineId];
        var line = FollowSplit(cue, index);
        var isLost = line is null || cue.LosesWord(from[index].Text, line.Text) || IsInsideJoined(cue, index);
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

    /// <summary>Where the cue's line is now. When it was split, the part that the cue belongs to.</summary>
    private ScriptLine? FollowSplit(Cue cue, int index)
    {
        var place = places[index];
        if (place < 0) return null;
        var (start, end) = Parts(oldWords[index], newWords, place, i => !isTaken[i] && IsAlike(to[i], to[place]));
        return to[start + cue.PartAfterSplit(to.Skip(start).Take(end - start + 1).Select(l => l.Text).ToList())];
    }

    /// <summary>Whether its line was joined with others on the side where the cue stands, which puts it in the middle of the new line.</summary>
    private bool IsInsideJoined(Cue cue, int index)
    {
        if (cue.Word is not null || places[index] < 0) return false;
        var (start, end) = Parts(newWords[places[index]], oldWords, index, i => places[i] < 0 && IsAlike(from[i], from[index]));
        return cue.Place == CuePlace.Before ? start < index : end > index;
    }

    private static bool IsAlike(ScriptLine a, ScriptLine b) => a.Kind == b.Kind && Character.Names.Equals(a.Speaker, b.Speaker);

    /// <summary>The lines around one, itself included, that together make up a longer line.</summary>
    /// <param name="whole">The words of the longer line.</param>
    private static (int Start, int End) Parts(string[] whole, List<string[]> lines, int index, Func<int, bool> isFree)
    {
        var left = whole.GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        Use(lines[index]);
        var (start, end) = (index, index);
        while (end + 1 < lines.Count && isFree(end + 1) && Use(lines[end + 1])) end++;
        while (start > 0 && isFree(start - 1) && Use(lines[start - 1])) start--;
        return (start, end);

        // Each word counts once, so a line that only repeats words is not a part.
        bool Use(string[] words)
        {
            var used = new List<string>();
            foreach (var word in words)
            {
                if (left.GetValueOrDefault(word) == 0) continue;
                left[word]--;
                used.Add(word);
            }
            if (used.Count * 2 > words.Length) return true;
            foreach (var word in used) left[word]++;
            return false;
        }
    }

    private static bool IsHeading(ScriptLine line) => line.Kind is ScriptLineKind.Act or ScriptLineKind.Scene;

    /// <summary>
    /// Matches headings by where the lines below them went. When a scene was split, its heading is that of the first part.
    /// A few stray lines are not enough, because another scene can have those too.
    /// </summary>
    private void MatchHeadings()
    {
        for (var i = 0; i < from.Count; i++)
        {
            if (!IsHeading(from[i]) || places[i] >= 0) continue;
            var (lines, found) = (0, new SortedDictionary<int, int>());
            var heading = -1;
            var read = -1; // Places only rise, so the new lines are read once.
            for (var j = i + 1; j < from.Count && !Ends(from[i].Kind, from[j].Kind); j++)
            {
                if (IsHeading(from[j])) continue;
                lines++;
                if (places[j] < 0) continue;
                if (read < 0) read = HeadingAbove(places[j], from[i].Kind);
                for (; read <= places[j]; read++) if (Ends(from[i].Kind, to[read].Kind)) heading = to[read].Kind == from[i].Kind ? read : -1;
                if (heading >= 0) found[heading] = found.GetValueOrDefault(heading) + 1;
            }
            foreach (var (place, count) in found)
            {
                if (count * 4 < lines) continue;
                if (IsFree(i, place)) places[i] = place;
                break;
            }
        }

        // An act goes on through its scenes, and a scene ends at either.
        static bool Ends(ScriptLineKind heading, ScriptLineKind other) =>
            other == ScriptLineKind.Act || (heading == ScriptLineKind.Scene && other == ScriptLineKind.Scene);

        int HeadingAbove(int place, ScriptLineKind kind)
        {
            while (place > 0 && !Ends(kind, to[place].Kind)) place--;
            return place;
        }
    }

    /// <summary>Whether a match here keeps the order.</summary>
    private bool IsFree(int index, int place)
    {
        for (var i = index - 1; i >= 0; i--)
        {
            if (places[i] < 0) continue;
            if (places[i] >= place) return false;
            break;
        }
        for (var i = index + 1; i < places.Length; i++) if (places[i] >= 0) return places[i] > place;
        return true;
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
    /// <param name="key">Null for lines to leave out.</param>
    private void MatchEqual(Func<ScriptLine, string?> key)
    {
        // Two that are left out must not be equal either.
        var old = from.Select((line, index) => key(line) ?? $"\0old {index}").ToArray();
        var next = to.Select((line, index) => key(line) ?? $"\0new {index}").ToArray();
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
    private void MatchClose()
    {
        var ids = new Dictionary<string, int>();
        var (old, next) = (oldWords.Select(Ids).ToList(), newWords.Select(Ids).ToList());
        foreach (var gap in Gaps())
        {
            var pairs = new List<(int Old, int New, double Score, int Distance)>();
            var reach = Math.Clamp(MaxSearches / (gap.End - gap.Start), 1, MaxReach);
            for (var i = gap.Start; i < gap.End; i++)
            {
                if (IsHeading(from[i])) continue;
                var expected = gap.ToStart + (int)((long)(i - gap.Start) * (gap.ToEnd - gap.ToStart) / (gap.End - gap.Start));
                for (var j = Math.Max(gap.ToStart, expected - reach); j < Math.Min(gap.ToEnd, expected + reach + 1); j++)
                {
                    if (IsHeading(to[j])) continue;
                    var score = Shared(old[i], next[j]);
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
