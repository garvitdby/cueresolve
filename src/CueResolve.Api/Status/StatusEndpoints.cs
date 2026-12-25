using Microsoft.EntityFrameworkCore;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Status;

public record StatusResponse(DateTimeOffset DatabaseTime, string SchemaVersion);

public static class StatusEndpoints
{
    public static void MapStatusEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", async (AppDbContext db, CancellationToken ct) =>
        {
            var time = await db.Database
                .SqlQuery<DateTimeOffset>($"""SELECT now() AS "Value" """)
                .SingleAsync(ct);
            var migrations = await db.Database.GetAppliedMigrationsAsync(ct);
            return new StatusResponse(time, migrations.LastOrDefault() ?? "none");
        }).AllowAnonymous().WithName("GetStatus");
    }
}
