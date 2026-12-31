using CueResolve.Domain.Contacts;

namespace CueResolve.Domain.Scripts;

public static class SpeakerName
{
    private const int MaxWords = 4;

    // Labels that often stand where a name would.
    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "time", "place", "location", "setting", "set", "scene", "note", "notes", "characters", "cast", "date", "author", "title",
        "written by", "by", "music", "sound", "light", "lights",
        "समय", "स्थान", "पात्र", "नोट", "दृश्य", "मंच", "अंक", "लेखक", "संगीत", "प्रकाश",
    };

    public static string Clean(string name) => ContactDetails.CleanName(name).TrimEnd('.', ':', ' ');

    /// <summary>Takes "RAM (laughing) Come" apart into the name, "(laughing)" and "Come".</summary>
    /// <param name="Left">What is neither. Never dropped, because it is text of the play.</param>
    internal static (string Name, string? How, string Left) Split(string text)
    {
        var open = text.IndexOfAny(['(', '[']);
        if (open <= 0) return (Clean(text), null, "");
        string? how = null;
        var rest = text[open..];
        // Seldom more than two, and a limit keeps a line of nothing but brackets quick.
        for (var i = 0; i < 4 && rest.Length > 0 && rest[0] is '(' or '['; i++)
        {
            var close = rest.IndexOfAny([')', ']']);
            if (close < 0) break;
            var part = rest[..(close + 1)];
            if (!part.StartsWith("(CONT", StringComparison.OrdinalIgnoreCase)) how = how is null ? part : $"{how} {part}";
            rest = rest[(close + 1)..].TrimStart();
        }
        return (Clean(text[..open]), how, rest.Trim('.', ':', ' ').Length == 0 ? "" : rest);
    }

    internal static bool IsPossible(string name) =>
        name.Length is > 0 and <= ScriptLine.SpeakerMaxLength
        && name.Any(char.IsLetter)
        && name.IndexOfAny(['।', '?', '!', ',', ';', '"', '“', '”', '…', '(', ')', '[', ']']) < 0
        && !name.Contains("..")
        && Words(name) <= MaxWords
        && !NotNames.Contains(name)
        && !ScriptHeading.IsHeading(name)
        && !StageWords.StartWith(name);

    // A stop after one of these does not end a name.
    private static readonly HashSet<string> Titles = new(StringComparer.OrdinalIgnoreCase)
        { "mr", "mrs", "ms", "dr", "st", "prof", "sr", "jr", "lt", "capt", "col", "sgt", "rev", "gen", "fr", "hon" };

    /// <summary>"MR" and "J", as in "MR. SMITH" and "J. SMITH".</summary>
    internal static bool EndsInTitle(string text)
    {
        var word = text[(text.LastIndexOf(' ') + 1)..];
        return word.Length == 1 || Titles.Contains(word);
    }

    internal static int Words(string name) => name.Count(c => c == ' ') + 1;

    /// <summary>Only letters that have capitals can be in capitals, so this is never true for Hindi.</summary>
    internal static bool IsInCapitals(string text) => text.Any(char.IsUpper) && !text.Any(char.IsLower);
}

internal static class StageWords
{
    private static readonly string[] Starts =
        ["Enter ", "Re-enter ", "Exit ", "Exeunt ", "Curtain ", "Blackout ", "Lights ", "The End ", "End of ", "समाप्त ", "पर्दा ", "परदा ", "पटाक्षेप "];

    public static bool StartWith(string text)
    {
        var padded = text.TrimEnd('.', '।') + " ";
        return Starts.Any(start => padded.StartsWith(start, StringComparison.OrdinalIgnoreCase));
    }
}
