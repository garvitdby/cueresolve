namespace CueResolve.Domain.Scripts;

/// <summary>Fonts such as Kruti Dev show Hindi, but store Latin letters. Copied without the font, that is gibberish.</summary>
internal static class OldHindiFont
{
    // How Kruti Dev stores है, में, और, का, के, की, नहीं, को, से, हैं, था, पर and यह.
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
        { "gS", "gSA", "esa", "vkSj", "dk", "ds", "dh", "ugha", "dks", "ls", "gSa", "gSaA", "Fkk", "ij", ";g" };

    public static bool IsLikely(string text)
    {
        var words = text.Split((char[]?)null, 20_001, StringSplitOptions.RemoveEmptyEntries);
        var found = words.Count(Words.Contains);
        return found >= 5 && found * 25 >= words.Length;
    }
}
