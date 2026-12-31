using System.Text.RegularExpressions;

namespace CueResolve.Domain.Scripts;

/// <summary>Reads fountain.io files. Sections (#) are used for acts and (##) scenes, as plays do.</summary>
internal static partial class Fountain
{
    public static void Read(string text, ScriptLines script)
    {
        // Left out before splitting, because both can run over several lines.
        var lines = ScriptReader.Split(LeftOut().Replace(text, ""));
        var i = 0;
        if (lines.Count > 0 && TitlePage().IsMatch(lines[0]))
            while (i < lines.Count && lines[i].Length > 0) i++;

        for (; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Length == 0)
            {
                script.EndSpeech();
                continue;
            }
            var isAfterBlank = i == 0 || lines[i - 1].Length == 0;
            var isBeforeText = i + 1 < lines.Count && lines[i + 1].Length > 0;

            if (line.StartsWith('='))
            {
                // A page break or a synopsis.
            }
            else if (line.StartsWith('#')) Start(line.StartsWith("##") ? ScriptLineKind.Scene : ScriptLineKind.Act, line.TrimStart('#'));
            else if (line.StartsWith('.') && line.Length > 1 && line[1] != '.') Start(ScriptLineKind.Scene, line[1..]);
            else if (isAfterBlank && Place().IsMatch(line)) Start(ScriptLineKind.Scene, line);
            else if (isAfterBlank && ScriptHeading.TryRead(line, out var kind)) Start(kind, line);
            else if (isAfterBlank && isBeforeText && Name(line) is var (name, how) && script.IsAllowed(name)) script.StartSpeech(name, how);
            else if (script.IsInSpeech && line[0] == '(' && line[^1] == ')') script.AddHow(Plain(line));
            else if (script.IsInSpeech) script.Say(Plain(line.TrimStart('~')));
            else Start(ScriptLineKind.Direction, line.TrimStart('!', '~', '>').TrimEnd('<'));
        }
        script.EndSpeech();

        void Start(ScriptLineKind kind, string value)
        {
            script.EndSpeech();
            script.Add(kind, Plain(value));
        }
    }

    private static (string Name, string? How)? Name(string line)
    {
        if (line[0] is '!' or '>' or '~') return null;
        var isForced = line[0] == '@';
        var (name, how) = SpeakerName.Split(line.TrimStart('@').TrimEnd('^', ' '));
        if (!isForced && !SpeakerName.IsInCapitals(name)) return null;
        return SpeakerName.IsPossible(name) ? (name, how) : null;
    }

    /// <summary>Without the marks for bold, italics and underlining.</summary>
    private static string Plain(string text) => Emphasis().Replace(text, "$2").Trim();

    [GeneratedRegex(@"/\*.*?\*/|\[\[.*?\]\]", RegexOptions.Singleline)]
    private static partial Regex LeftOut();
    [GeneratedRegex(@"^(title|credit|author|authors|source|notes|draft date|date|contact|copyright)\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex TitlePage();
    [GeneratedRegex(@"^(int|ext|est|i/e|int\.?/ext)[. ]", RegexOptions.IgnoreCase)]
    private static partial Regex Place();
    [GeneratedRegex(@"(\*{1,3}|_)(?=\S)([^*_]+)(?<=\S)\1")]
    private static partial Regex Emphasis();
}
