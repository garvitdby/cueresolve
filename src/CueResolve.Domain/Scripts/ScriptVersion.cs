using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scripts;

// Stored by name in the database, so renaming a value needs a data migration.
public enum ScriptVersionStatus
{
    /// <summary>Being corrected. Only people who manage scripts may see it.</summary>
    Draft,
    /// <summary>The one every member reads.</summary>
    Current,
    Replaced,
}

/// <summary>A production's script as it was imported once, with later corrections. At most one is a draft and one is current.</summary>
public class ScriptVersion : ITenantOwned
{
    public const int NameMaxLength = 200;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ProductionId { get; init; }
    /// <summary>The file it came from, or what the person called the pasted text.</summary>
    public required string Name { get; init; }
    public ScriptVersionStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? PublishedAt { get; set; }
}

// Stored by name in the database, so renaming a value needs a data migration.
public enum ScriptLineKind
{
    Act,
    Scene,
    Speech,
    Direction,
}

/// <summary>One line, as short as the source had it, because cues will hang on lines.</summary>
public class ScriptLine : ITenantOwned
{
    public const int TextMaxLength = 2000;
    public const int SpeakerMaxLength = 60;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid VersionId { get; init; }
    /// <summary>Only the order matters. There are gaps, so a line can be added without moving the others.</summary>
    public required int Position { get; set; }
    public required ScriptLineKind Kind { get; set; }
    public required string Text { get; set; }
    /// <summary>Set for speeches, and only for them.</summary>
    public string? Speaker { get; set; }
}
