using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Observes sessions that wait for an advisory lock, so a test knows a contender is blocked before it releases the holder.</summary>
internal static class BlockedAdvisoryLocks
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    /// <summary>Waits until at least one session waits for an advisory lock.</summary>
    /// <param name="dataSource">A data source of the test database.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when a session waits.</returns>
    public static async Task WaitForOne(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await Eventually.Succeeds(async token =>
        {
            await using var query = dataSource.CreateCommand("SELECT count(*) FROM pg_catalog.pg_locks WHERE locktype = 'advisory' AND NOT granted");
            var waiting = (long)(await query.ExecuteScalarAsync(token))!;
            waiting.ShouldBeGreaterThan(0);
        }, Budget, TimeSpan.FromMilliseconds(25), ct);
    }
}
