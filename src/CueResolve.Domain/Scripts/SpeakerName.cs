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

    /// <summary>Takes "RAM (laughing)" apart into the name and "(laughing)".</summary>
    internal static (string Name, string? How) Split(string text)
    {
        var open = text.IndexOfAny(['(', '[']);
        if (open <= 0) return (Clean(text), null);
        var how = text[open..].TrimEnd('.', ':', ' ');
        var isContinued = how.StartsWith("(CONT", StringComparison.OrdinalIgnoreCase);
        return (Clean(text[..open]), isContinued || how[^1] is not (')' or ']') ? null : how);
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
