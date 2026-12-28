using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Productions;

// Stored by name in the database, so renaming a value needs a data migration.
public enum ProductionStatus
{
    Planning,
    InRehearsal,
    Running,
    Finished,
    Cancelled,
}

/// <summary>One show a group is working on, or has done.</summary>
public class Production : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public ProductionStatus Status { get; set; }
    public DateOnly? OpensOn { get; set; }
    public DateOnly? ClosesOn { get; set; }
    public DateTimeOffset CreatedAt { get; init; }

    public static bool AreInOrder(DateOnly? opensOn, DateOnly? closesOn) =>
        opensOn is null || closesOn is null || opensOn <= closesOn;
}
