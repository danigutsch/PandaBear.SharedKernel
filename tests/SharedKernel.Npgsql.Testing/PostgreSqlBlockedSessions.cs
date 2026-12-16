using Npgsql;

namespace SharedKernel.Npgsql.Testing;

/// <summary>Waits until sessions of a test database are blocked on a lock, so a test can release the lock at a known moment.</summary>
public static class PostgreSqlBlockedSessions
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);

    /// <summary>Waits until at least <paramref name="count" /> sessions of the data source's database wait for a lock.</summary>
    /// <param name="dataSource">The data source of the observed database; the query runs on a pooled connection of it.</param>
    /// <param name="count">The number of blocked sessions to wait for; it must be positive.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <param name="timeout">How long to wait; the default is 30 seconds.</param>
    /// <returns>A task that completes when enough sessions are blocked.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count" /> is not positive, or <paramref name="timeout" /> is not positive.</exception>
    /// <exception cref="TimeoutException">Fewer than <paramref name="count" /> sessions were blocked when the timeout elapsed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    public static async Task WaitForCount(NpgsqlDataSource dataSource, int count, CancellationToken ct, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        await WaitUntil(
            dataSource,
            """
            SELECT count(*) >= @count FROM pg_catalog.pg_stat_activity
            WHERE datname = pg_catalog.current_database() AND wait_event_type = 'Lock'
            """,
            command => command.Parameters.AddWithValue("count", (long)count),
            $"{count} session(s) blocked on a lock",
            timeout,
            ct).ConfigureAwait(false);
    }

    /// <summary>Waits until a session of the data source's database waits for a lock that the given server process holds.</summary>
    /// <param name="dataSource">The data source of the observed database; the query runs on a pooled connection of it.</param>
    /// <param name="blockingProcessId">The server process that holds the lock, for example <see cref="NpgsqlConnection.ProcessID" />.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <param name="timeout">How long to wait; the default is 30 seconds.</param>
    /// <returns>A task that completes when a session is blocked by the process.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout" /> is not positive.</exception>
    /// <exception cref="TimeoutException">No session was blocked by the process when the timeout elapsed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    public static async Task WaitForBlockedBy(NpgsqlDataSource dataSource, int blockingProcessId, CancellationToken ct, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        await WaitUntil(
            dataSource,
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_catalog.pg_stat_activity
                WHERE datname = pg_catalog.current_database() AND @blocker = ANY(pg_catalog.pg_blocking_pids(pid)))
            """,
            command => command.Parameters.AddWithValue("blocker", blockingProcessId),
            $"a session blocked by process {blockingProcessId}",
            timeout,
            ct).ConfigureAwait(false);
    }

    private static async Task WaitUntil(
        NpgsqlDataSource dataSource,
        string sql,
        Action<NpgsqlCommand> addParameters,
        string description,
        TimeSpan? timeout,
        CancellationToken ct)
    {
        var budget = timeout ?? DefaultTimeout;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(budget, TimeSpan.Zero, nameof(timeout));

        await using var command = dataSource.CreateCommand(sql);
        addParameters(command);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(budget);
        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            do
            {
                if (await command.ExecuteScalarAsync(limit.Token).ConfigureAwait(false) is true)
                {
                    return;
                }
            }
            while (await timer.WaitForNextTickAsync(limit.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Waited {budget} for {description}.");
        }
    }
}
