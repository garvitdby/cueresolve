using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

/// <summary>A place a group rehearses, works or performs in.</summary>
public class Venue : ITenantOwned
{
    public const int NameMaxLength = 100;
    public const int AddressMaxLength = 300;
    public const int NoteMaxLength = 2000;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Address { get; set; }
    /// <summary>Every member can read it.</summary>
    public string? Note { get; set; }
}
