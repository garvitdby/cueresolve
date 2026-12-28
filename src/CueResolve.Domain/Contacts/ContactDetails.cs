using System.Text;
using System.Text.RegularExpressions;

namespace CueResolve.Domain.Contacts;

/// <summary>Puts typed and imported details into one format, so the same person can be recognized twice.</summary>
public static partial class ContactDetails
{
    /// <summary>Trims, joins repeated spaces, and unifies the ways Unicode can write the same Hindi letter.</summary>
    public static string CleanName(string? name) =>
        Spaces().Replace((name ?? "").Replace("\0", ""), " ").Trim().Normalize(NormalizationForm.FormC);

    /// <summary>False when there is a value but it is not an email address. Blank is fine and gives null.</summary>
    public static bool TryCleanEmail(string? input, out string? email)
    {
        email = (input ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0) email = null;
        return email is null || (email.Length <= Contact.EmailMaxLength && EmailShape().IsMatch(email));
    }

    /// <summary>False when there is a value but it is not a phone number. Blank is fine and gives null.</summary>
    public static bool TryCleanPhone(string? input, out string? phone)
    {
        phone = null;
        // Spreadsheets save numbers stored as decimals with a trailing ".0".
        var text = TrailingZero().Replace((input ?? "").Trim(), "$1");
        var clean = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsDigit(c)) clean.Append((int)char.GetNumericValue(c)); // also turns ९८ into 98
            else if (c == '+' && clean.Length == 0) clean.Append(c);
            else if (!char.IsWhiteSpace(c) && !char.IsControl(c) && !"-–().'\u200b\u202a\u202c".Contains(c)) return false;
        }
        if (clean.Length == 0) return true;

        var number = clean.ToString();
        if (number.StartsWith("00")) number = "+" + number[2..];
        if (IndianMobile().Match(number) is { Success: true } mobile) number = "+91" + mobile.Groups[1].Value;
        phone = number;
        return PhoneShape().IsMatch(number);
    }

    public static List<string> CleanTags(IEnumerable<string> tags) =>
        tags.Select(t => CleanName(t).ToLowerInvariant()).Where(t => t.Length > 0).Distinct().ToList();

    public static string? CleanNote(string? note)
    {
        note = (note ?? "").Replace("\0", "").Trim();
        return note.Length == 0 ? null : note;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
    [GeneratedRegex(@"^[^\s@\p{C}]+@[^\s@\p{C}]+\.[^\s@\p{C}]+$")]
    private static partial Regex EmailShape();
    [GeneratedRegex(@"^(\d+)\.0$")]
    private static partial Regex TrailingZero();
    [GeneratedRegex(@"^(?:\+?91|0)?([6-9][0-9]{9})$")]
    private static partial Regex IndianMobile();
    [GeneratedRegex(@"^\+?[0-9]{7,15}$")]
    private static partial Regex PhoneShape();
}
