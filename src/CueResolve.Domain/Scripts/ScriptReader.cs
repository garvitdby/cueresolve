using CueResolve.Domain.Contacts;

namespace CueResolve.Domain.Scripts;

public record ReadLine(ScriptLineKind Kind, string Text, string? Speaker = null);

/// <param name="Error">For the person importing. When set, there are no lines.</param>
/// <param name="HasOldHindiFont">It looks typed in a font such as Kruti Dev, which stores Hindi as Latin letters.</param>
public record ReadScript(IReadOnlyList<ReadLine> Lines, string? Error = null, bool HasOldHindiFont = false);

/// <summary>Turns a script file or pasted text into lines. It guesses, so people correct the result.</summary>
public static class ScriptReader
{
    public const int MaxLines = 10_000;

    /// <param name="notNames">Found as speakers before, but the person said they are not.</param>
    public static ReadScript Read(string fileName, string text, IEnumerable<string> notNames)
    {
        var lines = new ScriptLines(notNames);
        var start = text.AsSpan(0, Math.Min(text.Length, 500)).TrimStart("\uFEFF \r\n\t");
        string? error = null;
        if (fileName.EndsWith(".fdx", StringComparison.OrdinalIgnoreCase) || start.StartsWith("<?xml") || start.StartsWith("<FinalDraft"))
            error = FinalDraft.Read(text, lines);
        else if (fileName.EndsWith(".fountain", StringComparison.OrdinalIgnoreCase))
            Fountain.Read(text, lines);
        else
            PlainText.Read(text, lines);

        if (error is null && lines.Found.Count == 0) error = "There is no text in this script.";
        if (error is null && lines.Found.Count > MaxLines) error = $"A script can have up to {MaxLines} lines.";
        return error is null ? new(lines.Found, null, OldHindiFont.IsLikely(text)) : new([], error);
    }

    /// <summary>Clean lines of the source. Blank ones are kept, because they separate speeches.</summary>
    internal static List<string> Split(string text) =>
        text.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n').Select(ContactDetails.CleanName).ToList();
}

/// <summary>Collects lines while a script is read.</summary>
internal class ScriptLines(IEnumerable<string> notNames)
{
    private readonly HashSet<string> _notNames = notNames.Select(SpeakerName.Clean).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _spellings = new(StringComparer.OrdinalIgnoreCase);
    private string? _speaker;
    private string? _how;
    private bool _hasSpoken;

    public List<ReadLine> Found { get; } = [];
    public bool IsInSpeech => _speaker is not null;

    public bool IsAllowed(string name) => !_notNames.Contains(name);

    public void Add(ScriptLineKind kind, string text)
    {
        foreach (var part in Parts(text)) Found.Add(new(kind, part));
    }

    /// <param name="how">What stood in brackets after the name.</param>
    public void StartSpeech(string name, string? how)
    {
        EndSpeech();
        // HAMLET and Hamlet are one person, called what came first.
        if (!_spellings.TryGetValue(name, out _speaker)) _spellings[name] = _speaker = name;
        (_hasSpoken, _how) = (false, how);
    }

    public void AddHow(string how)
    {
        // A file of nothing but these would otherwise build one ever longer text.
        if (_how?.Length > ScriptLine.TextMaxLength) Say(how);
        else _how = _how is null ? how : $"{_how} {how}";
    }

    public void Say(string text)
    {
        if (_how is not null) (text, _how) = ($"{_how} {text}", null);
        foreach (var part in Parts(text)) Found.Add(new(ScriptLineKind.Speech, part, _speaker));
        _hasSpoken = true;
    }

    /// <summary>A name that nothing followed is kept as a direction, so no text is lost.</summary>
    public void EndSpeech()
    {
        if (_speaker is not null && !_hasSpoken) Add(ScriptLineKind.Direction, _how is null ? _speaker : $"{_speaker} {_how}");
        else if (_how is not null) Add(ScriptLineKind.Direction, _how);
        (_speaker, _how) = (null, null);
    }

    private static IEnumerable<string> Parts(string text)
    {
        var start = 0;
        while (text.Length - start > ScriptLine.TextMaxLength)
        {
            var last = start + ScriptLine.TextMaxLength - 1;
            var space = text.LastIndexOf(' ', last, ScriptLine.TextMaxLength - 1);
            // Never between the two halves of one character.
            var end = space > 0 ? space : char.IsHighSurrogate(text[last]) ? last : last + 1;
            yield return text[start..end];
            start = end;
            while (start < text.Length && text[start] == ' ') start++;
        }
        if (start < text.Length) yield return text[start..];
    }
}
