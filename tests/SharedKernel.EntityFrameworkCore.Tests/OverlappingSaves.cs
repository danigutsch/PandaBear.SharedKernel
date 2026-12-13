using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Runs two saves whose transactions overlap on the PostgreSQL server.</summary>
internal static class OverlappingSaves
{
    /// <summary>Saves one context in an open transaction, starts the other save, and commits when that one waits for the first.</summary>
    /// <param name="dataSource">The data source of the database.</param>
    /// <param name="winner">The context that writes first.</param>
    /// <param name="loser">The context whose save waits and then fails.</param>
    /// <param name="parser">The parser of the provider.</param>
    /// <param name="ct">Cancels the saves.</param>
    /// <returns>The conflict that the second save reports.</returns>
    internal static async Task<ConcurrencyConflictException> ExpectConflict(
        NpgsqlDataSource dataSource,
        DbContext winner,
        DbContext loser,
        IConstraintViolationParser parser,
        CancellationToken ct)
    {
        await using var transaction = await winner.Database.BeginTransactionAsync(ct);
        await winner.SaveChangesTranslatingConflicts(parser, ct);
        var losing = loser.SaveChangesTranslatingConflicts(parser, ct);
        await PostgreSqlBlockedStatements.WaitForBlockedBy(dataSource, ((NpgsqlConnection)winner.Database.GetDbConnection()).ProcessID, ct);
        await transaction.CommitAsync(ct);

        var save = async () => await losing;
        return await save.ShouldThrow<ConcurrencyConflictException>();
    }
}
