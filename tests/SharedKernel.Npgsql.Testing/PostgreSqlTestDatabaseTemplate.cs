namespace SharedKernel.Npgsql.Testing;

/// <summary>
/// Describes how to prepare a database that a <see cref="PostgreSqlTestDatabasePool"/> copies for every lease, so that a suite applies its
/// migrations once instead of once per test. Keep one instance for all tests that share the schema: a pool prepares one database for each
/// instance it is given.
/// </summary>
public sealed class PostgreSqlTestDatabaseTemplate
{
    private readonly Func<string, CancellationToken, Task> _prepare;

    /// <summary>Creates a template from the work that prepares its database.</summary>
    /// <param name="prepare">
    /// Applies the migrations and any shared data to an empty database. It receives a connection string for that database with
    /// <c>Pooling=false</c>, so that closing a connection ends its session, and the token of the caller whose
    /// <see cref="PostgreSqlTestDatabasePool.Create(PostgreSqlTestDatabaseTemplate, CancellationToken)"/> prepares the template. Each pool
    /// calls it once; after a failure the pool drops the database and the next call prepares a new one.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="prepare"/> is <see langword="null"/>.</exception>
    public PostgreSqlTestDatabaseTemplate(Func<string, CancellationToken, Task> prepare)
    {
        ArgumentNullException.ThrowIfNull(prepare);
        _prepare = prepare;
    }

    /// <summary>Runs the preparation against the database of the given connection string.</summary>
    internal async Task Prepare(string connectionString, CancellationToken ct) => await _prepare(connectionString, ct).ConfigureAwait(false);
}
