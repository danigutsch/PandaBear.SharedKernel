using System.Diagnostics.CodeAnalysis;
using Npgsql;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.Npgsql.Testing;

/// <summary>Owns an isolated PostgreSQL test database and its default data source.</summary>
public sealed class PostgreSqlTestDatabaseLease : IAsyncDisposable
{
    private const string IssuedNameJustification = "The database name is issued only by this fixture from a fixed ASCII prefix and Guid.";

    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SessionEndTimeout = TimeSpan.FromSeconds(5);

    private readonly string _administrativeConnectionString;
    private readonly Action<string> _onDropped;
    private int _disposed;

    private PostgreSqlTestDatabaseLease(
        string administrativeConnectionString,
        string connectionString,
        string databaseName,
        NpgsqlDataSource dataSource,
        Action<string> onDropped)
    {
        _administrativeConnectionString = administrativeConnectionString;
        ConnectionString = connectionString;
        _onDropped = onDropped;
        DatabaseName = databaseName;
        DataSource = dataSource;
    }

    /// <summary>Gets the fixture-issued database name. </summary>
    public string DatabaseName { get; }

    /// <summary>Gets the isolated database connection string. </summary>
    public string ConnectionString { get; }

    /// <summary>Gets the lease-owned data source. </summary>
    public NpgsqlDataSource DataSource { get; }

    /// <summary>Creates the named database with Npgsql's default pool settings; see the overload with pool options.</summary>
    internal static async Task<PostgreSqlTestDatabaseLease> Create(
        string serverConnectionString,
        string databaseName,
        Action<string> onDropped,
        CancellationToken ct) => await Create(serverConnectionString, databaseName, pool: null, onDropped, ct);

    /// <summary>
    /// Creates the named database on the server and opens a data source for it, dropping the database again if any later step fails. The
    /// lease's connection string, and with it every data source of the lease, uses <paramref name="pool"/> when one is given.
    /// </summary>
    internal static async Task<PostgreSqlTestDatabaseLease> Create(
        string serverConnectionString,
        string databaseName,
        PostgreSqlConnectionPoolOptions? pool,
        Action<string> onDropped,
        CancellationToken ct) => await Create(serverConnectionString, databaseName, templateName: null, pool, onDropped, ct);

    /// <summary>
    /// Creates the named database as for the overload without a template, as a copy of the fixture-owned database
    /// <paramref name="templateName"/> when one is given. No session may be connected to that database.
    /// </summary>
    [SuppressMessage(
        RuleCategories.Security,
        RuleIds.CA2100,
        Justification = "Both database names use a fixed ASCII prefix and Guid.NewGuid().ToString(\"N\").")]
    internal static async Task<PostgreSqlTestDatabaseLease> Create(
        string serverConnectionString,
        string databaseName,
        string? templateName,
        PostgreSqlConnectionPoolOptions? pool,
        Action<string> onDropped,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverConnectionString);
        EnsureOwnedDatabaseName(databaseName);
        if (templateName is not null)
        {
            EnsureOwnedDatabaseName(templateName);
        }

        ArgumentNullException.ThrowIfNull(onDropped);

        var administrativeConnectionString = new NpgsqlConnectionStringBuilder(serverConnectionString)
        {
            Database = "postgres"
        }.ConnectionString;
        var databaseConnectionString = new NpgsqlConnectionStringBuilder(serverConnectionString)
        {
            Database = databaseName
        }.ConnectionString;
        if (pool is not null)
        {
            databaseConnectionString = pool.ApplyTo(databaseConnectionString);
        }

        try
        {
            await using var administrativeDataSource = NpgsqlDataSource.Create(administrativeConnectionString);
            await using var connection = await administrativeDataSource.OpenConnectionAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = templateName is null
                ? $"CREATE DATABASE \"{databaseName}\";"
                : $"CREATE DATABASE \"{databaseName}\" TEMPLATE \"{templateName}\";";
            _ = await command.ExecuteNonQueryAsync(ct);

            return new PostgreSqlTestDatabaseLease(
                administrativeConnectionString,
                databaseConnectionString,
                databaseName,
                NpgsqlDataSource.Create(databaseConnectionString),
                onDropped);
        }
        catch (Exception creationFailure)
        {
            try
            {
                await DropDatabase(administrativeConnectionString, databaseName).ConfigureAwait(false);
                onDropped(databaseName);
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException(
                    "PostgreSQL test database creation and cleanup failed.",
                    creationFailure,
                    cleanupFailure);
            }

            throw;
        }
    }

    /// <summary>Creates a named data source owned by the caller.</summary>
    /// <param name="name">The diagnostic data-source name.</param>
    /// <returns>The caller-owned data source.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is null, empty or whitespace.</exception>
    public NpgsqlDataSource CreateDataSource(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new NpgsqlDataSourceBuilder(ConnectionString) { Name = name }.Build();
    }

    /// <summary>Creates a caller-owned data source with a dedicated database role.</summary>
    /// <param name="name">The diagnostic data-source name.</param>
    /// <param name="username">The database role.</param>
    /// <param name="password">The role password.</param>
    /// <returns>The caller-owned data source.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="username"/> is null, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    public NpgsqlDataSource CreateDataSource(string name, string username, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentNullException.ThrowIfNull(password);
        var connectionString = new NpgsqlConnectionStringBuilder(ConnectionString)
        {
            Username = username,
            Password = password,
        }.ConnectionString;
        return new NpgsqlDataSourceBuilder(connectionString) { Name = name }.Build();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await PostgreSqlTestCleanup.Run(
            operationFailure: null,
            DataSource.DisposeAsync,
            async () =>
            {
                await DropDatabase(_administrativeConnectionString, DatabaseName).ConfigureAwait(false);
                _onDropped(DatabaseName);
            }).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes the named fixture-owned database refuse new connections and ends the sessions that are still connected to it, waiting for
    /// each to end, so that the database can be the template of another one.
    /// </summary>
    [SuppressMessage(
        RuleCategories.Security,
        RuleIds.CA2100,
        Justification = IssuedNameJustification)]
    internal static async Task RefuseConnections(string serverConnectionString, string databaseName, CancellationToken ct)
    {
        EnsureOwnedDatabaseName(databaseName);
        await using var dataSource = NpgsqlDataSource.Create(serverConnectionString);
        await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var refuse = connection.CreateCommand();
        refuse.CommandText = $"ALTER DATABASE \"{databaseName}\" WITH ALLOW_CONNECTIONS false;";
        _ = await refuse.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        await using var terminate = connection.CreateCommand();
        terminate.CommandText =
            "SELECT pg_terminate_backend(pid, @timeout) FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid();";
        _ = terminate.Parameters.AddWithValue("timeout", (long)SessionEndTimeout.TotalMilliseconds);
        _ = terminate.Parameters.AddWithValue("name", databaseName);
        _ = await terminate.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Force-drops the named fixture-owned database through the given server connection string, rejecting names the fixture did not issue before connecting.</summary>
    [SuppressMessage(
        RuleCategories.Security,
        RuleIds.CA2100,
        Justification = IssuedNameJustification)]
    internal static async Task DropDatabase(string serverConnectionString, string databaseName)
    {
        EnsureOwnedDatabaseName(databaseName);
        using var timeoutCts = new CancellationTokenSource(CleanupTimeout);
        await using var dataSource = NpgsqlDataSource.Create(serverConnectionString);
        await using var connection = await dataSource.OpenConnectionAsync(timeoutCts.Token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE);";
        _ = await command.ExecuteNonQueryAsync(timeoutCts.Token).ConfigureAwait(false);
    }

    private static void EnsureOwnedDatabaseName(string databaseName)
    {
        const string prefix = "test_";
        if (!databaseName.StartsWith(prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(databaseName[prefix.Length..], "N", out _))
        {
            throw new ArgumentException("PostgreSQL test database name is not fixture-owned.", nameof(databaseName));
        }
    }
}
