namespace CueResolve.Domain.Organizations;

public class OrganizationMember : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid UserId { get; init; }
    public required OrganizationRole Role { get; set; }
    public DateTimeOffset JoinedAt { get; init; }
}
