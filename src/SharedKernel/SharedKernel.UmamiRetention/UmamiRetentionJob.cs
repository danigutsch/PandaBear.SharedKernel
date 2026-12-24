using System.Diagnostics.CodeAnalysis;
using Npgsql;
using SharedKernel.CodeAnalysis;
using SharedKernel.Npgsql;

namespace SharedKernel.UmamiRetention;

/// <summary>
/// Enforces a storage period on the PostgreSQL database of a self-hosted Umami: rows older than the period become anonymous daily totals
/// (<see cref="UmamiDailyTotals"/>) and are deleted from every table that holds rows about visits.
/// </summary>
public sealed class UmamiRetentionJob
{
    private static readonly long LockKey = PostgreSqlAdvisoryLockKey.FromUtf8Sha256BigEndian("SharedKernel.UmamiRetention");

    private readonly NpgsqlDataSource _dataSource;
    private readonly UmamiRetentionOptions _options;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates the job.</summary>
    /// <param name="dataSource">
    /// Umami's database. Umami's tables are in the first schema of the search path. The connection must keep its session, so it must not go
    /// through a proxy that pools transactions.
    /// </param>
    /// <param name="options">The period and the limits.</param>
    /// <param name="timeProvider">The clock that the period is measured from.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The period or the row limit is below 1, or the minimum of visitors is below 2.</exception>
    public UmamiRetentionJob(NpgsqlDataSource dataSource, UmamiRetentionOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.RowMonths, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MinimumVisitors, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.BatchRows, 1);
        _dataSource = dataSource;
        _options = options;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Processes every whole day before the cutoff and returns. Each batch is one transaction, so a failure keeps every row that has no total,
    /// and the next run continues there. A run with nothing to do changes nothing.
    /// </summary>
    /// <param name="ct">Cancels the run between or within batches; finished batches stay.</param>
    /// <returns>The counts of this run.</returns>
    /// <exception cref="UmamiRetentionException">Another run is in progress, or the database does not have the supported layout.</exception>
    /// <exception cref="NpgsqlException">The database refused a statement or is not reachable.</exception>
    public async Task<UmamiRetentionReport> Run(CancellationToken ct)
    {
        using var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        if (!await Ask(connection, UmamiRetentionSql.TryLock, ct, ("key", LockKey)).ConfigureAwait(false))
        {
            throw new UmamiRetentionException("Another retention run is in progress on this database. Nothing was changed.");
        }

        try
        {
            return await RunLocked(connection, ct).ConfigureAwait(false);
        }
        finally
        {
            // WHY: A broken connection has already lost its session and the lock with it.
            if (connection.FullState == System.Data.ConnectionState.Open)
            {
                await Ask(connection, UmamiRetentionSql.Unlock, CancellationToken.None, ("key", LockKey)).ConfigureAwait(false);
            }
        }
    }

    private async Task<UmamiRetentionReport> RunLocked(NpgsqlConnection connection, CancellationToken ct)
    {
        await UmamiLayout.Check(connection, ct).ConfigureAwait(false);
        if (!await Ask(connection, UmamiRetentionSql.TotalsExist, ct).ConfigureAwait(false))
        {
            using var create = new NpgsqlCommand(UmamiRetentionSql.CreateTotals, connection);
            await create.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        var firstKeptDay = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime).AddMonths(-_options.RowMonths);
        var cutoff = firstKeptDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        long aggregated = 0, deleted = 0, suppressed = 0, undated = 0;

        while (true)
        {
            var batch = await Count(
                connection,
                UmamiRetentionSql.AggregateAndDelete,
                ct,
                ("cutoff", cutoff),
                ("rows", (long)_options.BatchRows),
                ("minimum", _options.MinimumVisitors)).ConfigureAwait(false);
            if (batch is [0, ..])
            {
                break;
            }

            if (batch is [_, 0, ..])
            {
                throw new UmamiRetentionException("The oldest expired day has an event that no batch can take, such as one dated infinity.");
            }

            deleted += batch[1];
            aggregated += batch[2];
            suppressed += batch[3];
        }

        foreach (var delete in UmamiRetentionSql.Deletes)
        {
            long[] rows;
            do
            {
                rows = await Count(connection, delete, ct, ("cutoff", cutoff), ("rows", (long)_options.BatchRows)).ConfigureAwait(false);
                deleted += rows[0];
                undated += rows[1];
            }
            while (rows[0] >= _options.BatchRows);
        }

        return new UmamiRetentionReport(firstKeptDay, aggregated, deleted, suppressed, undated);
    }

    private static async Task<bool> Ask(NpgsqlConnection connection, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return await command.ExecuteScalarAsync(ct).ConfigureAwait(false) is true;
    }

    private static async Task<long[]> Count(NpgsqlConnection connection, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        await reader.ReadAsync(ct).ConfigureAwait(false);
        return [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetInt64)];
    }

    [SuppressMessage(RuleCategories.Security, RuleIds.CA2100, Justification = "Every statement is a constant of UmamiRetentionSql, and values are parameters.")]
    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }
}
