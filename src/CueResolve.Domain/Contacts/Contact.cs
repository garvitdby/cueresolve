using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Contacts;

/// <summary>One real person in a group, whether or not they have a login.</summary>
public class Contact : ITenantOwned
{
    public const int NameMaxLength = 200;
    public const int EmailMaxLength = 256;
    public const int PhoneMaxLength = 16;
    public const int NoteMaxLength = 2000;
    public const int TagMaxLength = 30;
    public const int MaxTags = 10;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public List<string> Tags { get; set; } = [];
    /// <summary>Private: never shown to the person it is about unless their role lets them see all contacts.</summary>
    public string? Note { get; set; }
    /// <summary>The login of the member this is, or null for someone who has not joined.</summary>
    public Guid? UserId { get; set; }
    public DateTimeOffset CreatedAt { get; init; }

    public static Contact ForUser(Guid userId, string name, string? email, DateTimeOffset now) => new()
    {
        Name = name.Length > 0 ? name : "Member",
        Email = ContactDetails.TryCleanEmail(email, out var clean) ? clean : null,
        UserId = userId,
        CreatedAt = now,
    };

    /// <summary>Takes over another record of the same person. This one's own details win.</summary>
    public void Absorb(Contact duplicate)
    {
        if (UserId is not null && duplicate.UserId is not null)
            throw new InvalidOperationException("Two contacts that both have logins cannot be merged.");
        Phone ??= duplicate.Phone;
        Email ??= duplicate.Email;
        UserId ??= duplicate.UserId;
        Tags = Tags.Union(duplicate.Tags).Take(MaxTags).ToList();
        var note = string.Join("\n", new[] { Note, duplicate.Note }.Where(n => n is not null).Distinct());
        Note = note.Length == 0 ? null : note[..Math.Min(note.Length, NoteMaxLength)];
    }
}
