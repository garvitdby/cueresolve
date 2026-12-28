using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<TenantContext>();
        services.AddDbContext<AppDbContext>((provider, options) => options
            .UseNpgsql(
                provider.GetRequiredService<IConfiguration>().GetConnectionString("Default"),
                npgsql => npgsql.EnableRetryOnFailure())
            .AddInterceptors(new TenantSaveInterceptor()));

        return services;
    }

    public static IServiceCollection AddPersistedDataProtection(this IServiceCollection services)
    {
        services.AddDataProtection()
            .SetApplicationName("CueResolve")
            .PersistKeysToDbContext<AppDbContext>();
        return services;
    }
}
