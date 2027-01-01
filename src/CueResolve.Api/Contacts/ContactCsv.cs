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
    public enum Column { Name, FirstName, LastName, Phone, Email, Tags, Note }

    private static readonly Dictionary<string, Column> Headings = CsvSheet.Headings(new Dictionary<Column, string[]>
    {
        [Column.Name] = ["name", "fullname", "contactname", "membername", "नाम"],
        [Column.FirstName] = ["firstname", "givenname"],
        [Column.LastName] = ["lastname", "surname", "familyname"],
        [Column.Phone] = ["phone", "phoneno", "phonenumber", "mobile", "mobileno", "mobilenumber", "whatsapp", "whatsappno",
            "whatsappnumber", "contact", "contactno", "contactnumber", "phone1value", "फोन", "फ़ोन", "मोबाइल"],
        [Column.Email] = ["email", "emailid", "emailaddress", "mail", "gmail", "email1value", "ईमेल"],
        [Column.Tags] = ["tags", "tag", "department", "dept", "role", "group", "team", "skills"],
        [Column.Note] = ["notes", "note", "remarks", "remark", "comments", "comment"],
    });

    public static CsvContacts Read(string csv)
    {
        var sheet = CsvSheet.Read(csv, Headings, Column.Name, Column.FirstName);
        return new(sheet.Rows.Select(ToContact).ToList(), sheet.IgnoredColumns, sheet.Error);
    }

    private static CsvContact ToContact(CsvRow<Column> row)
    {
        var name = ContactDetails.CleanName(row[Column.Name]);
        if (name.Length == 0) name = ContactDetails.CleanName($"{row[Column.FirstName]} {row[Column.LastName]}");
        var phoneIsValid = ContactDetails.TryCleanPhone(row[Column.Phone], out var phone);
        var emailIsValid = ContactDetails.TryCleanEmail(row[Column.Email], out var email);
        var tags = ContactDetails.CleanTags(row[Column.Tags].Split([',', ';', '/', '|']));
        var note = ContactDetails.CleanNote(row[Column.Note]);

        var problem =
            name.Length == 0 ? "The name is missing."
            : name.Length > Contact.NameMaxLength ? "The name is too long."
            : !phoneIsValid && row[Column.Phone].Contains("E+", StringComparison.OrdinalIgnoreCase)
                ? "The spreadsheet shortened this phone number. Format the column as text, enter it again and save."
            : !phoneIsValid ? $"\"{CsvSheet.Shorten(row[Column.Phone])}\" is not one phone number."
            : !emailIsValid ? $"\"{CsvSheet.Shorten(row[Column.Email])}\" is not one email address."
            : tags.Count > Contact.MaxTags || tags.Any(t => t.Length > Contact.TagMaxLength)
                ? $"Use up to {Contact.MaxTags} tags of up to {Contact.TagMaxLength} characters each."
            : note?.Length > Contact.NoteMaxLength ? $"The note is longer than {Contact.NoteMaxLength} characters."
            : null;
        return new CsvContact(row.Line, CsvSheet.Shorten(name, Contact.NameMaxLength), phoneIsValid ? phone : null, emailIsValid ? email : null, tags, note, problem);
    }
}
