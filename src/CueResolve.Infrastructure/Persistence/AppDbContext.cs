using System.Reflection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Identity;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, TenantContext tenant)
    : IdentityUserContext<AppUser, Guid>(options), IDataProtectionKeyContext
{
    public const string TenantFilter = "Tenant";

    // Kept in the database because the host's disk is wiped on every restart.
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<Invite> Invites => Set<Invite>();

    /// <summary>Read by the query filters each time a query runs.</summary>
    public Guid? CurrentOrganizationId => tenant.OrganizationId;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>().Property(u => u.DisplayName).HasMaxLength(200);

        builder.Entity<Organization>(organization =>
        {
            organization.Property(o => o.Name).HasMaxLength(Organization.NameMaxLength);
            organization.Property(o => o.TimeZone).HasMaxLength(64);
            organization.HasQueryFilter(TenantFilter, o => o.Id == CurrentOrganizationId);
        });

        builder.Entity<OrganizationMember>(member =>
        {
            member.Property(m => m.Role).HasConversion<string>().HasMaxLength(32);
            member.HasIndex(m => new { m.OrganizationId, m.UserId }).IsUnique();
            member.HasOne<AppUser>().WithMany().HasForeignKey(m => m.UserId);
        });

        builder.Entity<Invite>(invite =>
        {
            invite.Property(i => i.Role).HasConversion<string>().HasMaxLength(32);
            invite.Property(i => i.TokenHash).HasMaxLength(64);
            invite.HasIndex(i => i.TokenHash).IsUnique();
            invite.HasOne<AppUser>().WithMany().HasForeignKey(i => i.CreatedByUserId);
        });

        // Every tenant-owned type gets its filter and foreign key here, so a new one cannot be forgotten.
        var configure = typeof(AppDbContext).GetMethod(nameof(ConfigureTenantOwned), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var type in builder.Model.GetEntityTypes().Select(e => e.ClrType).Where(typeof(ITenantOwned).IsAssignableFrom).ToList())
            configure.MakeGenericMethod(type).Invoke(this, [builder]);
    }

    private void ConfigureTenantOwned<T>(ModelBuilder builder) where T : class, ITenantOwned
    {
        builder.Entity<T>().HasQueryFilter(TenantFilter, e => e.OrganizationId == CurrentOrganizationId);
        builder.Entity<T>().HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId);
    }
}
