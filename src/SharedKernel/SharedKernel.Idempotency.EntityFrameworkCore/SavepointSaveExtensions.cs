using System.Transactions;
using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Idempotency.EntityFrameworkCore;

/// <summary>Saves a context so that a save that fails leaves an open transaction of the caller usable.</summary>
internal static class SavepointSaveExtensions
{
    /// <summary>
    /// Saves all changes behind a savepoint when the caller owns the transaction. EF Core sets the savepoint by itself only in a transaction
    /// begun on the context with automatic savepoints enabled; in any other transaction PostgreSQL would refuse every statement after the
    /// failed one, so this method sets the savepoint and returns to it.
    /// </summary>
    /// <param name="dbContext">The context.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="DbUpdateException">The save failed; an open transaction is back at its state before the save.</exception>
    public static async Task SaveChangesBehindSavepoint(this DbContext dbContext, CancellationToken ct)
    {
        if (!IsInTransactionWithoutSavepoints(dbContext))
        {
            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
            return;
        }

        // WORKAROUND: In a System.Transactions transaction EF Core otherwise closes the connection after each statement, and PostgreSQL refuses the
        // return to the savepoint on the reopened connection, so it stays open until the savepoint is released.
        await dbContext.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            await dbContext.Database.ExecuteSqlAsync($"SAVEPOINT idempotency_start", ct).ConfigureAwait(false);
            await SaveOrReturnToSavepoint(dbContext, ct).ConfigureAwait(false);
            await dbContext.Database.ExecuteSqlAsync($"RELEASE SAVEPOINT idempotency_start", ct).ConfigureAwait(false);
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static async Task SaveOrReturnToSavepoint(DbContext dbContext, CancellationToken ct)
    {
        try
        {
            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            await dbContext.Database.ExecuteSqlAsync($"ROLLBACK TO SAVEPOINT idempotency_start", ct).ConfigureAwait(false);
            throw;
        }
    }

    private static bool IsInTransactionWithoutSavepoints(DbContext dbContext) =>
        dbContext.Database.CurrentTransaction is null
            ? (dbContext.Database.GetEnlistedTransaction() ?? Transaction.Current) is not null
            : !dbContext.Database.AutoSavepointsEnabled;
}
