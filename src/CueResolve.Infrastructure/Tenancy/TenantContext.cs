using CueResolve.Domain.Organizations;

namespace CueResolve.Infrastructure.Tenancy;

/// <summary>The organization this request works in. Empty until set, and then tenant data is invisible.</summary>
public class TenantContext
{
    public Guid? OrganizationId { get; private set; }
    public OrganizationRole? Role { get; private set; }

    public void Enter(Guid organizationId, OrganizationRole? role = null)
    {
        if (OrganizationId is not null && OrganizationId != organizationId)
            throw new InvalidOperationException("A request cannot switch to another organization.");
        OrganizationId = organizationId;
        Role = role;
    }
}
