using System.Globalization;
using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scripts;

// Stored by name in the database, so renaming a value needs a data migration.
public enum CueType
{
    Light,
    Sound,
    Prop,
    Entrance,
    Exit,
    Other,
}

// Stored by name in the database, so renaming a value needs a data migration.
public enum CuePlace
{
    Before,
    After,
}

/// <summary>Something the stage manager calls during the show. It hangs on a line of the published script. Every member can read it.</summary>
public class Cue : ITenantOwned
{
    public const int WordMaxLength = 60;
    public const int NoteMaxLength = 500;
    public const int LostLineMaxLength = 300;
    public const decimal MaxNumber = 9999.99m;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    /// <summary>The line's version, kept here too so the database can keep numbers unique in it.</summary>
    public required Guid VersionId { get; init; }
    public required Guid LineId { get; set; }
    public required CueType Type { get; set; }
    /// <summary>Unique for its type. Decimals leave room for a cue between two others.</summary>
    public required decimal Number { get; set; }
    public required CuePlace Place { get; set; }
    /// <summary>A word in the line to go on, when it is neither at the start nor at the end.</summary>
    public string? Word { get; set; }
    public string? StandbyNote { get; set; }
    public string? GoNote { get; set; }
    /// <summary>
    /// Set when a new version no longer has the cue's line: what that line was. Until someone gives the cue a place,
    /// <see cref="LineId"/> is only a line near where it was.
    /// </summary>
    public string? LostLine { get; set; }

    public static bool IsPossible(decimal number) => number is > 0 and <= MaxNumber && decimal.Round(number, 2) == number;

    /// <summary>Which part of its line it belongs to once the line is split.</summary>
    public int PartAfterSplit(IReadOnlyList<string> parts)
    {
        if (Word is not null)
        {
            // "art" is not in "heart", unless it stands nowhere by itself.
            foreach (var isWhole in new[] { true, false })
                for (var i = 0; i < parts.Count; i++)
                    if (Has(parts[i], Word, isWhole)) return i;
        }
        return Place == CuePlace.Before ? 0 : parts.Count - 1;
    }

    /// <summary>Whether the word it goes on was in its line, and no longer is.</summary>
    public bool LosesWord(string before, string after) =>
        Word is not null && (Has(before, Word, isWhole: true) ? !Has(after, Word, isWhole: true) : Has(before, Word, isWhole: false) && !Has(after, Word, isWhole: false));

    /// <summary>A line as people recognize it, shortened when it is very long.</summary>
    public static string Describe(ScriptLine line)
    {
        var text = line.Speaker is null ? line.Text : $"{line.Speaker}: {line.Text}";
        if (text.Length <= LostLineMaxLength) return text;
        // An emoji takes two places, and the database refuses half of one.
        var end = LostLineMaxLength - 1;
        return $"{text[..(char.IsHighSurrogate(text[end - 1]) ? end - 1 : end)]}…";
    }

    private static bool Has(string text, string word, bool isWhole)
    {
        for (var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0;
            at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + word.Length;
            if (!isWhole || ((at == 0 || !IsInWord(text[at - 1])) && (end == text.Length || !IsInWord(text[end])))) return true;
        }
        return false;
    }

    /// <summary>Hindi writes vowels as marks on the letter, so those belong to the word too.</summary>
    private static bool IsInWord(char c) => char.IsLetterOrDigit(c)
        || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
}
