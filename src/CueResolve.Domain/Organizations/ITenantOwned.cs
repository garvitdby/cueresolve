namespace CueResolve.Domain.Organizations;

/// <summary>Data that belongs to one organization and must never be visible to another.</summary>
public interface ITenantOwned
{
    Guid OrganizationId { get; set; }
}
