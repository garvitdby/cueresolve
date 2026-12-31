using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Productions;

// Stored by name in the database, so renaming a value needs a data migration.
public enum TaskItemStatus
{
    ToDo,
    InProgress,
    Done,
}

/// <summary>Something a department has to get done for a production. Every member can read all of it.</summary>
public class TaskItem : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int NoteMaxLength = 2000;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ProductionId { get; init; }
    public required string Title { get; set; }
    public Department Department { get; set; }
    /// <summary>Someone in the production's team. A finished task keeps its person after they leave the team.</summary>
    public Guid? ContactId { get; set; }
    public DateOnly? DueOn { get; set; }
    public string? Note { get; set; }
    public TaskItemStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; private set; }

    public void MoveTo(TaskItemStatus status, DateTimeOffset now)
    {
        if (status == Status) return;
        Status = status;
        FinishedAt = status == TaskItemStatus.Done ? now : null;
    }
}
