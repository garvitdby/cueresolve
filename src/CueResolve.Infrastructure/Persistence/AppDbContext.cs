using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CueResolve.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    // Kept in the database because the host's disk is wiped on every restart.
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
}
