using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using CueResolve.Domain.Contacts;

namespace CueResolve.Api.Contacts;

/// <param name="Line">Where the row starts in the file.</param>
/// <param name="Problem">Why it cannot be imported, or null.</param>
public record CsvContact(int Line, string Name, string? Phone, string? Email, List<string> Tags, string? Note, string? Problem);

/// <param name="Error">Why the whole file cannot be used, or null.</param>
public record CsvContacts(List<CsvContact> Rows, List<string> IgnoredColumns, string? Error = null);

/// <summary>Reads contacts from a spreadsheet saved as CSV. Headings vary, so common ones are recognized.</summary>
public static class ContactCsv
{
    public const int MaxRows = 1000;

    private enum Column { Name, FirstName, LastName, Phone, Email, Tags, Note }

    private static readonly Dictionary<string, Column> Headings = new Dictionary<Column, string[]>
    {
        [Column.Name] = ["name", "fullname", "contactname", "membername", "नाम"],
        [Column.FirstName] = ["firstname", "givenname"],
        [Column.LastName] = ["lastname", "surname", "familyname"],
        [Column.Phone] = ["phone", "phoneno", "phonenumber", "mobile", "mobileno", "mobilenumber", "whatsapp", "whatsappno",
            "whatsappnumber", "contact", "contactno", "contactnumber", "phone1value", "फोन", "फ़ोन", "मोबाइल"],
        [Column.Email] = ["email", "emailid", "emailaddress", "mail", "gmail", "email1value", "ईमेल"],
        [Column.Tags] = ["tags", "tag", "department", "dept", "role", "group", "team", "skills"],
        [Column.Note] = ["notes", "note", "remarks", "remark", "comments", "comment"],
    }.SelectMany(c => c.Value.Select(heading => (Key: heading.Normalize(NormalizationForm.FormC), Column: c.Key)))
        .ToDictionary(h => h.Key, h => h.Column);

    public static CsvContacts Read(string csv)
    {
        csv = csv.TrimStart('\uFEFF').Replace("\0", "");
        using var parser = new CsvParser(new StringReader(csv), new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = Delimiter(csv),
            BadDataFound = null,
            TrimOptions = TrimOptions.Trim,
        });
        if (!parser.Read()) return Fail("The file is empty.");

        var columns = new Dictionary<Column, int>();
        var ignored = new List<string>();
        var header = parser.Record!;
        for (var i = 0; i < header.Length; i++)
        {
            var isKnown = Headings.TryGetValue(HeadingKey(header[i]), out var column);
            if (!(isKnown && columns.TryAdd(column, i)) && header[i].Length > 0) ignored.Add(header[i]);
        }
        if (!columns.ContainsKey(Column.Name) && !columns.ContainsKey(Column.FirstName))
            return Fail("No name column was found. The first row must hold column headings, and one must be \"Name\".");

        var rows = new List<CsvContact>();
        var line = parser.RawRow + 1;
        while (parser.Read())
        {
            var record = parser.Record!;
            if (record.Any(cell => cell.Length > 0))
            {
                if (rows.Count == MaxRows) return Fail($"The file has more than {MaxRows} rows. Split it into smaller files.");
                rows.Add(ToContact(line, record, columns));
            }
            line = parser.RawRow + 1;
        }
        return rows.Count == 0 ? Fail("The file has headings but no rows.") : new CsvContacts(rows, ignored);
    }

    private static CsvContact ToContact(int line, string[] record, Dictionary<Column, int> columns)
    {
        string Cell(Column column) => columns.TryGetValue(column, out var i) && i < record.Length ? record[i] : "";

        var name = ContactDetails.CleanName(Cell(Column.Name));
        if (name.Length == 0) name = ContactDetails.CleanName($"{Cell(Column.FirstName)} {Cell(Column.LastName)}");
        var phoneIsValid = ContactDetails.TryCleanPhone(Cell(Column.Phone), out var phone);
        var emailIsValid = ContactDetails.TryCleanEmail(Cell(Column.Email), out var email);
        var tags = ContactDetails.CleanTags(Cell(Column.Tags).Split([',', ';', '/', '|']));
        var note = ContactDetails.CleanNote(Cell(Column.Note));

        var problem =
            name.Length == 0 ? "The name is missing."
            : name.Length > Contact.NameMaxLength ? "The name is too long."
            : !phoneIsValid && Cell(Column.Phone).Contains("E+", StringComparison.OrdinalIgnoreCase)
                ? "The spreadsheet shortened this phone number. Format the column as text, enter it again and save."
            : !phoneIsValid ? $"\"{Shorten(Cell(Column.Phone))}\" is not one phone number."
            : !emailIsValid ? $"\"{Shorten(Cell(Column.Email))}\" is not one email address."
            : tags.Count > Contact.MaxTags || tags.Any(t => t.Length > Contact.TagMaxLength)
                ? $"Use up to {Contact.MaxTags} tags of up to {Contact.TagMaxLength} characters each."
            : note?.Length > Contact.NoteMaxLength ? $"The note is longer than {Contact.NoteMaxLength} characters."
            : null;
        return new CsvContact(line, Shorten(name, Contact.NameMaxLength), phoneIsValid ? phone : null, emailIsValid ? email : null, tags, note, problem);
    }

    /// <summary>Excel separates by comma, semicolon or tab, depending on the computer's region.</summary>
    private static string Delimiter(string csv)
    {
        var heading = csv.Split('\n', 2)[0];
        return new[] { ",", ";", "\t" }.MaxBy(d => heading.Split(d).Length)!;
    }

    // Marks are kept, because Hindi vowels are marks rather than letters.
    private static string HeadingKey(string heading) =>
        string.Concat(heading.Normalize(NormalizationForm.FormC).ToLowerInvariant()
            .Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)));

    private static string Shorten(string text, int length = 40) => text.Length <= length ? text : text[..length] + "…";

    private static CsvContacts Fail(string error) => new([], [], error);
}
