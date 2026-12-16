using Npgsql;

namespace SharedKernel.Npgsql.Testing;

/// <summary>
/// Holds a <c>SHARE ROW EXCLUSIVE</c> lock on tables in a transaction of its own, so concurrent inserts, updates and deletes into those
/// tables pause inside their save until <see cref="Commit" /> or disposal releases the lock. Reads are not blocked.
/// </summary>
public sealed class TableInsertLock : IAsyncDisposable
{
    // The names reach the server as one setting and are quoted there as identifiers, so no name is ever concatenated into SQL text.
    private const string NameSeparator = "\u001f";

    private const string LockStatement = """
        DO $$
        DECLARE
            table_name text;
        BEGIN
            FOREACH table_name IN ARRAY pg_catalog.string_to_array(pg_catalog.current_setting('sharedkernel.locked_tables'), pg_catalog.chr(31)) LOOP
                EXECUTE pg_catalog.format(
                    'LOCK TABLE %s IN SHARE ROW EXCLUSIVE MODE',
                    (SELECT pg_catalog.string_agg(pg_catalog.quote_ident(part), '.') FROM pg_catalog.unnest(pg_catalog.string_to_array(table_name, '.')) AS part));
            END LOOP;
        END $$;
        """;

    private readonly NpgsqlDataSource _dataSource;
    private readonly NpgsqlConnection _connection;
    private readonly NpgsqlTransaction _transaction;

    private TableInsertLock(NpgsqlDataSource dataSource, NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        _dataSource = dataSource;
        _connection = connection;
        _transaction = transaction;
    }

    /// <summary>Gets the server process of the control session that holds the lock, for <see cref="PostgreSqlBlockedSessions.WaitForBlockedBy" />.</summary>
    public int ProcessId => _connection.ProcessID;

    /// <summary>Opens a control session that takes the lock on the tables.</summary>
    /// <param name="dataSource">The data source of the test database; the control session holds one pooled connection until disposal.</param>
    /// <param name="tables">
    /// The tables to lock. A name is a table name or <c>schema.table</c>; each part is quoted as an identifier, so it is matched
    /// case-sensitively and cannot contain a dot.
    /// </param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>The held lock.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource" /> or <paramref name="tables" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="tables" /> is empty or has an empty name or part.</exception>
    /// <exception cref="PostgresException">A table does not exist or the lock is refused.</exception>
    public static async Task<TableInsertLock> Take(NpgsqlDataSource dataSource, IReadOnlyCollection<string> tables, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.Count == 0)
        {
            throw new ArgumentException("Name at least one table to lock.", nameof(tables));
        }

        foreach (var table in tables)
        {
            ValidateTable(table);
        }

        var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            try
            {
                await using var setting = new NpgsqlCommand("SELECT pg_catalog.set_config('sharedkernel.locked_tables', @tables, true);", connection, transaction);
                _ = setting.Parameters.AddWithValue("tables", string.Join(NameSeparator, tables));
                _ = await setting.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                await using var command = new NpgsqlCommand(LockStatement, connection, transaction);
                _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                return new TableInsertLock(dataSource, connection, transaction);
            }
            catch
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Waits until at least <paramref name="count" /> sessions of the database wait on a lock.</summary>
    /// <param name="count">The number of blocked sessions to wait for; it must be positive.</param>
    /// <param name="ct">A token that can cancel the wait.</param>
    /// <param name="timeout">How long to wait; the default is 30 seconds.</param>
    /// <returns>A task that completes when enough sessions are blocked.</returns>
    /// <exception cref="TimeoutException">Fewer sessions were blocked when the timeout elapsed.</exception>
    public async Task WaitForWaiters(int count, CancellationToken ct, TimeSpan? timeout = null) =>
        await PostgreSqlBlockedSessions.WaitForCount(_dataSource, count, ct, timeout).ConfigureAwait(false);

    /// <summary>Commits the control transaction, which releases the lock so the paused commands continue.</summary>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>A task that completes when the lock is released.</returns>
    public async Task Commit(CancellationToken ct) => await _transaction.CommitAsync(ct).ConfigureAwait(false);

    /// <summary>Releases the lock, rolling back the control transaction unless it was committed, and returns the connection to the pool.</summary>
    /// <returns>A task that completes when the control session is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        await _transaction.DisposeAsync().ConfigureAwait(false);
        await _connection.DisposeAsync().ConfigureAwait(false);
    }

    private static void ValidateTable(string table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.Contains(NameSeparator, StringComparison.Ordinal) || table.Split('.').Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException($"The table name '{table}' is empty, has an empty part or contains a control separator.", nameof(table));
        }
    }
}
