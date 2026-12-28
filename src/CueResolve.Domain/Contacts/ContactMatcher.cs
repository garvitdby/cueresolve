namespace CueResolve.Domain.Contacts;

/// <summary>Finds rows of an import that are already known. Expects cleaned details.</summary>
public class ContactMatcher
{
    private readonly HashSet<string> _emails = [], _phones = [], _names = [];

    public void Add(string name, string? phone, string? email)
    {
        if (email is not null) _emails.Add(email);
        if (phone is not null) _phones.Add(phone);
        _names.Add(NameKey(name));
    }

    /// <summary>What it matches on, or null for someone new. Names only count when there is nothing better.</summary>
    public string? Match(string name, string? phone, string? email)
    {
        if (email is not null && _emails.Contains(email)) return "email";
        if (phone is not null && _phones.Contains(phone)) return "phone";
        return email is null && phone is null && _names.Contains(NameKey(name)) ? "name" : null;
    }

    private static string NameKey(string name) => name.ToLowerInvariant();
}
