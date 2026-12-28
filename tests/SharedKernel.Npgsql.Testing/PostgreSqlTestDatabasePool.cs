using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Npgsql;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.Npgsql.Testing;

/// <summary>Issues isolated test databases on a caller-owned PostgreSQL server.</summary>
[SuppressMessage(RuleCategories.Usage, RuleIds.CA2213, Justification = "The semaphore never allocates a wait handle and must remain available for concurrent or retrying disposal calls.")]
public sealed class PostgreSqlTestDatabasePool : IAsyncDisposable
{
    private readonly Func<CancellationToken, Task<string>> _resolveServerConnectionString;
    private readonly ConcurrentDictionary<string, PostgreSqlTestDatabaseLease?> _databases = new(StringComparer.Ordinal);
    private readonly Dictionary<PostgreSqlTestDatabaseTemplate, string> _templates = [];
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly PostgreSqlConnectionPoolOptions? _leases;
    private string? _connectionString;
    private bool _disposed;

    /// <summary>Creates a pool without starting or taking ownership of the server.</summary>
    /// <param name="serverConnectionString">A connection string with permission to create databases.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="serverConnectionString"/> is <see langword="null"/>, blank, or not a connection string.
    /// </exception>
    [OverloadResolutionPriority(1)] // A null literal keeps binding here, as it did before the resolver overload existed.
    public PostgreSqlTestDatabasePool(string serverConnectionString)
        : this(CreateFixedResolver(serverConnectionString))
    {
    }

    /// <summary>
    /// Creates a pool that resolves the server connection string when the first database is created,
    /// without starting or taking ownership of the server.
    /// </summary>
    /// <param name="resolveServerConnectionString">
    /// Returns a connection string with permission to create databases. It runs inside the pool's gate with the
    /// token of the caller that needs it. The first successful result is kept; a failed or cancelled
    /// resolution registers nothing and the next <see cref="Create(CancellationToken)"/> resolves again. A pool that never
    /// created a database never calls it. A <see langword="null"/> or blank result is a defect of the resolver:
    /// <see cref="Create(CancellationToken)"/> fails with <see cref="InvalidOperationException"/> rather than waiting for a server,
    /// so a resolver that is not ready yet must wait or throw. Other failures of the resolver reach the caller
    /// of <see cref="Create(CancellationToken)"/> unchanged.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="resolveServerConnectionString"/> is <see langword="null"/>.
    /// </exception>
    public PostgreSqlTestDatabasePool(Func<CancellationToken, Task<string>> resolveServerConnectionString)
    {
        ArgumentNullException.ThrowIfNull(resolveServerConnectionString);
        _resolveServerConnectionString = resolveServerConnectionString;
    }

    /// <summary>
    /// Creates a pool without starting or taking ownership of the server, whose leased databases use bounded and named connection pools.
    /// </summary>
    /// <param name="serverConnectionString">A connection string with permission to create databases.</param>
    /// <param name="leases">
    /// The pool options of every leased database: its <see cref="PostgreSqlTestDatabaseLease.ConnectionString"/>, its data source, and the
    /// data sources it creates. They do not apply to the short administrative connections that create and drop databases.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="serverConnectionString"/> is <see langword="null"/>, blank, or not a connection string, or when
    /// <paramref name="leases"/> would give it an idle lifetime shorter than its pruning interval.
    /// </exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="leases"/> is <see langword="null"/>.</exception>
    [OverloadResolutionPriority(1)] // A null literal binds here, as it does for the constructor without options.
    public PostgreSqlTestDatabasePool(string serverConnectionString, PostgreSqlConnectionPoolOptions leases)
        : this(CreateFixedResolver(serverConnectionString, leases ?? throw new ArgumentNullException(nameof(leases))), leases)
    {
    }

    /// <summary>
    /// Creates a pool that resolves the server connection string when the first database is created, whose leased databases use bounded
    /// and named connection pools.
    /// </summary>
    /// <param name="resolveServerConnectionString">
    /// Returns a connection string with permission to create databases, as for
    /// <see cref="PostgreSqlTestDatabasePool(Func{CancellationToken, Task{string}})"/>. A result that <paramref name="leases"/> cannot be
    /// applied to fails <see cref="Create(CancellationToken)"/> with <see cref="ArgumentException"/>, registers nothing, and is resolved again next time.
    /// </param>
    /// <param name="leases">The pool options of every leased database, its data source, and the data sources it creates.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="resolveServerConnectionString"/> or <paramref name="leases"/> is <see langword="null"/>.
    /// </exception>
    public PostgreSqlTestDatabasePool(Func<CancellationToken, Task<string>> resolveServerConnectionString, PostgreSqlConnectionPoolOptions leases)
        : this(resolveServerConnectionString)
    {
        ArgumentNullException.ThrowIfNull(leases);
        _leases = leases;
    }

    /// <summary>Gets a snapshot of databases awaiting successful cleanup.</summary>
    public IReadOnlyCollection<string> OwnedDatabaseNames => Array.AsReadOnly(_databases.Keys.ToArray());

    /// <summary>Creates a new isolated database with an internally generated name.</summary>
    /// <param name="ct">Cancels acquisition without cancelling subsequent cleanup.</param>
    /// <returns>A lease owned by the caller and tracked until successful cleanup.</returns>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="ct"/> is cancelled while the caller waits for the pool, while the server connection
    /// string is resolved, or while the database is created.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when the pool is disposed; the server is not resolved.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the resolver returns <see langword="null"/> or a blank connection string; no database is registered
    /// and the next call resolves again.
    /// </exception>
    public async Task<PostgreSqlTestDatabaseLease> Create(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var connectionString = await ResolveConnectionString(ct).ConfigureAwait(false);
            return await CreateRegistered(connectionString, templateName: null, _leases, ct).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>
    /// Creates a new isolated database as a copy of the template's database, which the pool prepares on the first call for that
    /// template and drops when it is disposed.
    /// </summary>
    /// <param name="template">
    /// The template to copy. The first call creates an empty database, runs the template's preparation on it, then makes that database
    /// refuse connections and ends the sessions still connected to it, because PostgreSQL copies only a database that nobody is
    /// connected to. Later calls only copy. The preparation runs inside the pool's gate, so other calls of the pool wait for it. A
    /// failed or cancelled preparation drops the database, and the next call prepares a new one.
    /// </param>
    /// <param name="ct">Cancels the preparation and the acquisition without cancelling subsequent cleanup.</param>
    /// <returns>A lease owned by the caller and tracked until successful cleanup.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="ct"/> is cancelled while the caller waits for the pool, while the server connection
    /// string is resolved, while the template is prepared, or while the database is created.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when the pool is disposed; the server is not resolved.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the resolver returns <see langword="null"/> or a blank connection string; no database is registered
    /// and the next call resolves again.
    /// </exception>
    public async Task<PostgreSqlTestDatabaseLease> Create(PostgreSqlTestDatabaseTemplate template, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(template);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var connectionString = await ResolveConnectionString(ct).ConfigureAwait(false);
            if (!_templates.TryGetValue(template, out var templateName))
            {
                templateName = await Prepare(template, connectionString, ct).ConfigureAwait(false);
                _templates.Add(template, templateName);
            }

            return await CreateRegistered(connectionString, templateName, _leases, ct).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc />
    [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "Teardown must attempt every owned database before reporting failures.")]
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;

            // WHY: A database name is registered only after the server connection string was resolved.
            if (_connectionString is not { } connectionString)
            {
                return;
            }

            List<Exception> failures = [];
            foreach (var (name, lease) in _databases.ToArray())
            {
                try
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync().ConfigureAwait(false);
                    }

                    // WHY: A failed lease disposal remains registered, even when it was already attempted.
                    if (_databases.ContainsKey(name))
                    {
                        await PostgreSqlTestDatabaseLease.DropDatabase(connectionString, name).ConfigureAwait(false);
                        OnDropped(name);
                    }
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
            }

            if (failures.Count != 0)
            {
                throw new AggregateException("PostgreSQL test database pool cleanup failed.", failures);
            }
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    // A fixed connection string is rejected at construction, exactly as before the lazy constructor existed.
    private static Func<CancellationToken, Task<string>> CreateFixedResolver(string serverConnectionString, PostgreSqlConnectionPoolOptions? leases = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverConnectionString);
        var connectionString = Normalize(serverConnectionString);
        _ = leases?.ApplyTo(connectionString);
        return _ => Task.FromResult(connectionString);
    }

    private static string Normalize(string serverConnectionString)
    {
        return new NpgsqlConnectionStringBuilder(serverConnectionString) { Database = "postgres" }.ConnectionString;
    }

    private async Task<PostgreSqlTestDatabaseLease> CreateRegistered(
        string connectionString,
        string? templateName,
        PostgreSqlConnectionPoolOptions? leases,
        CancellationToken ct)
    {
        var databaseName = $"test_{Guid.NewGuid():N}";
        if (!_databases.TryAdd(databaseName, null))
        {
            throw new InvalidOperationException("A duplicate PostgreSQL test database was registered.");
        }

        var lease = await PostgreSqlTestDatabaseLease.Create(connectionString, databaseName, templateName, leases, OnDropped, ct).ConfigureAwait(false);
        _databases[databaseName] = lease;
        return lease;
    }

    // The template's database is a lease that the pool keeps, so disposal drops it with the others.
    private async Task<string> Prepare(PostgreSqlTestDatabaseTemplate template, string connectionString, CancellationToken ct)
    {
        var database = await CreateRegistered(connectionString, templateName: null, leases: null, ct).ConfigureAwait(false);
        try
        {
            var unpooled = new NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = false }.ConnectionString;
            await template.Prepare(unpooled, ct).ConfigureAwait(false);
            await PostgreSqlTestDatabaseLease.RefuseConnections(connectionString, database.DatabaseName, ct).ConfigureAwait(false);
            return database.DatabaseName;
        }
        catch (Exception preparationFailure)
        {
            await PostgreSqlTestCleanup.Run(preparationFailure, database.DisposeAsync).ConfigureAwait(false);
            throw;
        }
    }

    private async Task<string> ResolveConnectionString(CancellationToken ct)
    {
        if (_connectionString is { } resolved)
        {
            return resolved;
        }

        var serverConnectionString = await _resolveServerConnectionString(ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(serverConnectionString))
        {
            throw new InvalidOperationException("The PostgreSQL server connection string resolver returned no connection string.");
        }

        var normalized = Normalize(serverConnectionString);

        // WHY: Options that do not fit the server connection string fail before any database is registered.
        _ = _leases?.ApplyTo(normalized);
        _connectionString = normalized;
        return _connectionString;
    }

    private void OnDropped(string name)
    {
        _ = _databases.TryRemove(name, out _);
    }
}
