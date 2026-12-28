using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Activity;

// Stored by name in the database, so renaming a value needs a data migration.
public enum ActivityAction
{
    OrganizationCreated,
    MemberJoined,
    MemberLeft,
    MemberRemoved,
    RoleChanged,
    InviteCreated,
    InviteRevoked,
    ContactAdded,
    ContactChanged,
    ContactDeleted,
    ContactsMerged,
    ContactsImported,
    ProductionCreated,
    ProductionChanged,
    ProductionDeleted,
    TeamMemberAdded,
    TeamMemberChanged,
    TeamMemberRemoved,
}

/// <summary>One thing a member did. It must never hold a phone number, email, private note or invite token.</summary>
public class ActivityEntry : ITenantOwned
{
    public const int YearsKept = 1;

    // Time-ordered, so sorting by it gives the order things happened in.
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public DateTimeOffset At { get; init; }
    public required Guid ActorUserId { get; init; }
    public required ActivityAction Action { get; init; }
    /// <summary>The name of the person it was done to, copied because a deleted contact cannot be looked up.</summary>
    public string? Subject { get; init; }
    /// <summary>The production it was about, copied for the same reason.</summary>
    public string? ProductionTitle { get; init; }
    public OrganizationRole? PreviousRole { get; init; }
    public OrganizationRole? Role { get; init; }
    public int? Count { get; init; }
}
