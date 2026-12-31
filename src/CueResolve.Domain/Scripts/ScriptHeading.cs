using System.Text.RegularExpressions;

namespace CueResolve.Domain.Scripts;

/// <summary>Finds "ACT ONE", "Scene 2: A forest", "पहला अंक" and "दृश्य २".</summary>
internal static partial class ScriptHeading
{
    private const int MaxLength = 150;
    private const string Act = "act|अंक|अङ्क";
    private const string Scene = "scene|दृश्य|सीन";
    private const string Number =
        "[0-9०-९]{1,3}[a-z]?|[ivxlc]{1,7}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve"
        + "|एक|दो|तीन|चार|पाँच|पांच|छह|छः|छ|सात|आठ|नौ|दस";
    private const string Order =
        "first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|last|final"
        + "|पहला|दूसरा|तीसरा|चौथा|पाँचवाँ|पाँचवां|पांचवां|पांचवाँ|छठा|छठवाँ|सातवाँ|सातवां|आठवाँ|आठवां|नौवाँ|नौवां|दसवाँ|दसवां"
        + "|प्रथम|द्वितीय|तृतीय|चतुर्थ|पंचम|पञ्चम|षष्ठ|सप्तम|अष्टम|नवम|दशम|अंतिम|अन्तिम";
    private const string End = @"(?=$|[\s,.:;()\[\]।–—-])";

    public static bool IsHeading(string line) => TryRead(line, out _);

    public static bool TryRead(string line, out ScriptLineKind kind)
    {
        kind = ScriptLineKind.Scene;
        var text = line.Trim('(', ')', '[', ']', '*', '_', '#', '=', '-', '–', '—', ' ');
        if (text.Length is 0 or > MaxLength) return false;
        if (Alone().IsMatch(text) || SceneNamed().IsMatch(text)) return true;
        if (Numbered().Match(text) is not { Success: true } match) return false;
        // "ACT I, SCENE 2" starts a scene.
        if (match.Groups["act"].Success && !SceneInside().IsMatch(text)) kind = ScriptLineKind.Act;
        return true;
    }

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex($@"^(?:(?:(?<act>{Act})|{Scene})\s*[-–—:.#]?\s*(?:{Number}){End}|(?:{Order})\s+(?:(?<act>{Act})|{Scene}){End})", Options)]
    private static partial Regex Numbered();
    [GeneratedRegex($@"(?:^|[\s,.:;–—-])(?:(?:{Scene})\s*[-–—:.#]?\s*(?:{Number})|(?:{Order})\s+(?:{Scene})){End}", Options)]
    private static partial Regex SceneInside();
    [GeneratedRegex($@"^(?:{Scene})\s*[:–—-]\s*\S", Options)]
    private static partial Regex SceneNamed();
    [GeneratedRegex(@"^(?:prologue|epilogue|प्रस्तावना|उपसंहार|मंगलाचरण)[.:।]?$", Options)]
    private static partial Regex Alone();
}
