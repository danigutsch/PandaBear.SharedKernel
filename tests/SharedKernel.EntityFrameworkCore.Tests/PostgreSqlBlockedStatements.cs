using Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Observes statements that wait for a lock on the PostgreSQL server.</summary>
internal static class PostgreSqlBlockedStatements
{
    /// <summary>Waits until a statement of the database waits for a lock that the given server process holds.</summary>
    /// <param name="dataSource">The data source of the observed database.</param>
    /// <param name="blockingProcessId">The server process that holds the lock.</param>
    /// <param name="ct">Cancels the wait.</param>
    public static async Task WaitForBlockedBy(NpgsqlDataSource dataSource, int blockingProcessId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM pg_stat_activity
                WHERE datname = current_database() AND @blocker = ANY(pg_blocking_pids(pid))
            )
            """;
        command.Parameters.AddWithValue("blocker", blockingProcessId);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        while (await timer.WaitForNextTickAsync(limit.Token))
        {
            if (await command.ExecuteScalarAsync(limit.Token) is true)
            {
                return;
            }
        }
    }
}
