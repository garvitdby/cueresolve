using Microsoft.EntityFrameworkCore;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Organizations;

public static class DbTransactions
{
    /// <summary>Makes changes that depend on each other wait their turn. Call it first inside a transaction.</summary>
    public static Task LockOrganization(this AppDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "Organizations" WHERE "Id" = {db.CurrentOrganizationId} FOR UPDATE""", ct);

    /// <summary>
    /// Runs the work in one transaction, and again from the start if the connection drops.
    /// Commits when the work returns true.
    /// </summary>
    public static Task<bool> InTransaction(this AppDbContext db, Func<Task<bool>> work, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (!await work()) return false;
            // Not cancelled halfway, or nobody would know whether it was saved.
            await transaction.CommitAsync(CancellationToken.None);
            return true;
        });
}
