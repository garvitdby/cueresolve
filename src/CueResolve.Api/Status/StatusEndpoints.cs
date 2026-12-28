using Microsoft.EntityFrameworkCore;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Status;

/// <param name="Commit">The code that is answering. The schema version cannot show that, because old code reads it too.</param>
public record StatusResponse(DateTimeOffset DatabaseTime, string SchemaVersion, string? Commit);

public static class StatusEndpoints
{
    public static void MapStatusEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", async (AppDbContext db, IConfiguration config, CancellationToken ct) =>
        {
            var time = await db.Database
                .SqlQuery<DateTimeOffset>($"""SELECT now() AS "Value" """)
                .SingleAsync(ct);
            var migrations = await db.Database.GetAppliedMigrationsAsync(ct);
            return new StatusResponse(time, migrations.LastOrDefault() ?? "none", config["RENDER_GIT_COMMIT"]);
        }).AllowAnonymous().WithName("GetStatus");
    }
}
