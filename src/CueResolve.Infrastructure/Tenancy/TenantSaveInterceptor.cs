using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Infrastructure.Tenancy;

/// <summary>Query filters only protect reads. This stops writes that reach outside the current organization.</summary>
public class TenantSaveInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Check(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Check(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Check(DbContext? context)
    {
        if (context is not AppDbContext db) return;
        foreach (var entry in db.ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;

            var organizationId = entry.Property(e => e.OrganizationId);
            if (entry.State == EntityState.Added && organizationId.CurrentValue == Guid.Empty && db.CurrentOrganizationId is { } current)
                organizationId.CurrentValue = current;

            if (db.CurrentOrganizationId is null
                || organizationId.CurrentValue != db.CurrentOrganizationId
                || (entry.State != EntityState.Added && organizationId.OriginalValue != db.CurrentOrganizationId))
                throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} belongs to another organization.");
        }
    }
}
