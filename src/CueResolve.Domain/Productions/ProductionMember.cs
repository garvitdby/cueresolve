using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Productions;

// Stored by name in the database, so renaming a value needs a data migration.
public enum Department
{
    Direction,
    Production,
    StageManagement,
    Cast,
    Lights,
    Sound,
    Set,
    Props,
    CostumeAndMakeUp,
    FrontOfHouse,
}

/// <summary>A person's work in one department of a production. It gives them no extra access.</summary>
public class ProductionMember : ITenantOwned
{
    public const int JobTitleMaxLength = 100;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ProductionId { get; init; }
    public required Guid ContactId { get; set; }
    public required Department Department { get; set; }
    public string? JobTitle { get; set; }
}
