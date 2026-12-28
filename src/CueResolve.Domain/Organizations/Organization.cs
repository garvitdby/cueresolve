namespace CueResolve.Domain.Organizations;

public class Organization
{
    public const int NameMaxLength = 100;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public string TimeZone { get; set; } = "Asia/Kolkata";
    public DateTimeOffset CreatedAt { get; init; }
}
