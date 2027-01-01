using CueResolve.Domain.Scripts;
using static CueResolve.Domain.Scripts.ScriptLineKind;

namespace CueResolve.UnitTests;

public class ScriptComparisonTests
{
    /// <summary>"Ram: Come" is a speech, "# Scene 1" a heading, and anything else a direction.</summary>
    private static List<ScriptLine> Script(params string[] lines)
    {
        var version = Guid.NewGuid();
        return lines.Select((line, index) =>
        {
            var parts = line.Split(": ", 2);
            return new ScriptLine
            {
                VersionId = version,
                Position = index,
                Kind = line.StartsWith("# ") ? Scene : parts.Length == 2 ? Speech : Direction,
                Text = line.StartsWith("# ") ? line[2..] : parts[^1],
                Speaker = parts.Length == 2 ? parts[0] : null,
            };
        }).ToList();
    }

    /// <summary>For every old line the index of its new one, or -1.</summary>
    private static int[] Places(List<ScriptLine> from, List<ScriptLine> to)
    {
        var comparison = new ScriptComparison(from, to);
        return from.Select(l => comparison.Find(l.Id) is { } line ? to.IndexOf(line) : -1).ToArray();
    }

    private static Cue CueOn(ScriptLine line, string? word = null, CuePlace place = CuePlace.Before) =>
        new() { VersionId = line.VersionId, LineId = line.Id, Type = CueType.Light, Number = 1, Place = place, Word = word, GoNote = "Slow" };

    [Fact]
    public void Lines_are_found_again_around_new_and_deleted_ones()
    {
        var old = Script("# Scene 1", "Ram: Who is there?", "Sita: Yes.", "Ram: Speak louder!", "Sita: Yes.", "Curtain");
        var next = Script("# Scene 1", "A storm.", "Ram: Who is there?", "Sita: Yes.", "Sita: Yes.", "Curtain", "Music");
        Assert.Equal([0, 2, 3, -1, 4, 5], Places(old, next));
        Assert.Equal(Enumerable.Range(0, 6), Places(old, old));
    }

    [Fact]
    public void Small_corrections_keep_a_line_and_big_ones_do_not()
    {
        var old = Script("Ram: Who is there tonight", "Ram: Nobody saw the king", "Ram: बच्चा नारायण दास!", "Ram: Go.");
        Assert.Equal([0, 1, 2, 3], Places(old, Script("Ram: WHO is there, tonight?", "Ram: Nobody saw the old king", "Ram: बच्चे नारायण दास", "Raghav: Go.")));
        Assert.Equal([0, -1, 1, 2], Places(old, Script("Ram: Who is there?", "Ram: बच्चा नारायण दास!", "Ram: Go.")));
        Assert.Equal([-1, -1, -1, 3], Places(old, Script("Ram: Come in", "Ram: A horse", "Ram: कौन है?", "Ram: Go.")));
    }

    [Fact]
    public void A_repeated_line_stays_with_its_neighbours()
    {
        var old = Script("Ram: Yes.", "Ram: The first thing", "Ram: Yes.", "Ram: The second one", "Ram: Yes.");
        var next = Script("Ram: The first thing", "Ram: Yes.", "Ram: The second one", "Ram: Yes.");
        Assert.Equal([-1, 0, 1, 2, 3], Places(old, next));
    }

    [Fact]
    public void Changes_come_in_the_order_of_the_script()
    {
        var old = Script("# Scene 1", "Ram: Who is there?", "Sita: Leave now", "Curtain");
        var next = Script("# Scene 1", "Ram: Who is there tonight?", "Ravi: Something else", "Curtain", "Music");
        Assert.Equal(
            [("Who is there?", "Who is there tonight?"), ("Leave now", null), (null, "Something else"), (null, "Music")],
            new ScriptComparison(old, next).Changes().Select(c => (c.Before?.Text, c.After?.Text)));
        Assert.Empty(new ScriptComparison(old, old).Changes());
        Assert.Equal(4, new ScriptComparison([], old).Changes().Count());
        Assert.Equal(4, new ScriptComparison(old, []).Changes().Count());
    }

    [Fact]
    public void Cues_follow_their_line_or_wait_near_it()
    {
        var old = Script("Ram: Who is there?", "Ram: Open the castle gate", "Sita: Leave now");
        var next = Script("Ram: Who is there?", "Ram: Open the palace gate", "Music");
        var comparison = new ScriptComparison(old, next);

        var cue = comparison.Carry(CueOn(old[1], "gate"));
        Assert.Equal((next[1].VersionId, next[1].Id, "gate", "Slow", null), (cue.VersionId, cue.LineId, cue.Word, cue.GoNote, cue.LostLine));
        // The line is there, but not the word to go on.
        cue = comparison.Carry(CueOn(old[1], "castle"));
        Assert.Equal((next[1].Id, "Ram: Open the castle gate"), (cue.LineId, cue.LostLine));
        cue = comparison.Carry(CueOn(old[2]));
        Assert.Equal((next[1].Id, "Sita: Leave now"), (cue.LineId, cue.LostLine));

        // Still without a place when the script is replaced once more.
        cue.LostLine = "Older line";
        var again = new ScriptComparison(next, next).Carry(cue);
        Assert.Equal((next[1].Id, "Older line"), (again.LineId, again.LostLine));
        Assert.Equal(next[0].Id, new ScriptComparison(Script("Gone"), next) is var other ? other.Carry(CueOn(other.From[0])).LineId : default);
    }

    [Fact]
    public void Long_lines_are_shortened()
    {
        var line = Script($"Ram: {new string('x', ScriptLine.TextMaxLength)}")[0];
        Assert.Equal(Cue.LostLineMaxLength, Cue.Describe(line).Length);
        // Never in the middle of an emoji, which the database would refuse.
        for (var i = 290; i < 300; i++)
            Assert.DoesNotContain('\uFFFD', System.Text.Encoding.UTF8.GetString(
                System.Text.Encoding.UTF8.GetBytes(Cue.Describe(Script(new string('x', i) + "🎭🎭🎭🎭🎭🎭🎭")[0]))));
    }

    [Fact]
    public void Headings_follow_the_lines_below_them()
    {
        var old = Script("# Scene 1", "Ram: Who is there?", "# Scene 2", "Sita: Leave now", "Curtain", "# Scene 3", "Ravi: Good morning");
        // A new scene gives the later ones another number.
        var next = Script("# Scene 1", "Ram: Who is there?", "# Scene 2", "Asha: A horse!", "# Scene 3", "Sita: Leave now", "Curtain",
            "# Scene 4", "Ravi: Good morning");
        Assert.Equal([0, 1, 4, 5, 6, 7, 8], Places(old, next));
        Assert.Equal([0, 1, -1, -1, 2, 3, 5, 6, 7], Places(next, Script("# Scene 1", "Ram: Who is there?", "# Scene 2", "Sita: Leave now",
            "Music", "Curtain", "# Scene 3", "Ravi: Good morning")));
        // Another scene in the same place is not the same scene, but one that was only rewritten is.
        Assert.Equal([-1, -1], Places(Script("# Scene 3A", "Ram: Who is there?"), Script("# Scene 3B", "Asha: A horse!")));
        Assert.Equal([0, -1], Places(Script("# Scene 3", "Ram: Who is there?"), Script("# Scene 3", "Asha: A horse!")));
        // Split in two, it starts where the first part does.
        Assert.Equal([0, 1, 3, 4], Places(Script("# Scene 1", "Ram: One thing", "Sita: Leave now", "Curtain"),
            Script("# Opening", "Ram: One thing", "# Scene 2", "Sita: Leave now", "Curtain")));
        Assert.Equal([0, 1, 2], Places(Script("# ACT", "# Scene 1", "Ram: Yes."), Script("# ACT", "# Scene 1", "Ram: Yes.")));
    }

    [Fact]
    public void Cues_keep_their_end_of_a_line_that_was_split_or_joined()
    {
        var one = Script("Ravi: First", "Ram: Who is there? Speak now please", "Sita: Me");
        var two = Script("Ravi: First", "Ram: Who is there?", "Ram: Speak now please", "Sita: Me");
        var split = new ScriptComparison(one, two);
        Assert.Equal((two[1].Id, null), Place(split, CueOn(one[1])));
        Assert.Equal((two[2].Id, null), Place(split, CueOn(one[1], place: CuePlace.After)));
        Assert.Equal((two[2].Id, null), Place(split, CueOn(one[1], "now")));
        Assert.Equal((two[1].Id, null), Place(split, CueOn(one[1], "there", CuePlace.After)));

        var joined = new ScriptComparison(two, one);
        // Between the two there is no end of a line any more.
        Assert.Equal((one[1].Id, null), Place(joined, CueOn(two[1])));
        Assert.Equal((one[1].Id, "Ram: Who is there?"), Place(joined, CueOn(two[1], place: CuePlace.After)));
        Assert.Equal((one[1].Id, "Ram: Speak now please"), Place(joined, CueOn(two[2])));

        // A new line that only shares a word is not a part.
        var longer = Script("Ravi: First", "Ram: Who is there? Speak now please", "Ram: Speak, or I will call the guards", "Sita: Me");
        Assert.Equal((longer[1].Id, null), Place(new(one, longer), CueOn(one[1], place: CuePlace.After)));

        static (Guid, string?) Place(ScriptComparison comparison, Cue cue) => comparison.Carry(cue) is var c ? (c.LineId, c.LostLine) : default;
    }

    [Fact]
    public void Very_different_scripts_are_compared_quickly()
    {
        var words = string.Join(' ', Enumerable.Range(0, 60).Select(i => (char)('a' + i % 26)));
        var old = Script(Enumerable.Range(0, ScriptReader.MaxLines).Select(i => $"Ram: {words} {i}").ToArray());
        var next = Script(Enumerable.Range(0, ScriptReader.MaxLines).Select(i => $"Sita: {words} {-i - 1}x").ToArray());
        var same = Script(Enumerable.Repeat("Ram: Yes.", ScriptReader.MaxLines).ToArray());
        var others = Script(Enumerable.Repeat("Sita: Yes. Yes.", ScriptReader.MaxLines).ToArray());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        _ = new ScriptComparison(old, next);
        _ = new ScriptComparison(same, others);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"Took {clock.Elapsed}.");
    }
}
