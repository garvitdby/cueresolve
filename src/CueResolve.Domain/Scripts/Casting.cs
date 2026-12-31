using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scripts;

/// <summary>
/// Someone in the play. It belongs to the production and not to a script version, so the casting outlives a new version.
/// Whoever speaks in the script is a character without being stored here; one is stored when there is something to
/// remember, such as who plays them. The two are matched by name, whatever the capitals.
/// </summary>
public class Character : ITenantOwned
{
    public static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ProductionId { get; init; }
    public required string Name { get; set; }
}

// Stored by name in the database, so renaming a value needs a data migration.
public enum CastingPart
{
    Main,
    Understudy,
}

/// <summary>A person playing a character. Only people in the production's team can be cast.</summary>
public class Casting : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid CharacterId { get; set; }
    public required Guid ContactId { get; set; }
    public required CastingPart Part { get; set; }
}

/// <summary>A character who is in a scene without speaking, which the script cannot tell.</summary>
public class SilentPart : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid CharacterId { get; set; }
    /// <summary>The scene's heading.</summary>
    public required Guid LineId { get; set; }
}
