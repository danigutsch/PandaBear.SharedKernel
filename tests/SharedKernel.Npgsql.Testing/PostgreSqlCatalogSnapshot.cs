using System.Data;
using Npgsql;

namespace SharedKernel.Npgsql.Testing;

/// <summary>
/// The structure of selected PostgreSQL schemas, read from <c>pg_catalog</c>, for comparing a database before and after
/// a migration rehearsal. It captures schema names, tables, columns, constraints, indexes, triggers, views, sequences,
/// and functions, and no roles, privileges, owners, or rows.
/// </summary>
/// <remarks>
/// Two snapshots are equal when they hold the same objects with the same definitions. A column's definition holds its
/// position among the live columns of its table, not its attribute number, so a column dropped and added again in the
/// same place compares equal. NOT NULL constraints, which PostgreSQL 18 also records in <c>pg_constraint</c>, are left
/// out; the column's nullability captures them.
/// </remarks>
public sealed class PostgreSqlCatalogSnapshot : IEquatable<PostgreSqlCatalogSnapshot>
{
    private readonly PostgreSqlCatalogObject[] _objects;

    private PostgreSqlCatalogSnapshot(PostgreSqlCatalogObject[] objects) => _objects = objects;

    /// <summary>Gets the captured objects, ordered by kind, schema, table, and name.</summary>
    public IReadOnlyList<PostgreSqlCatalogObject> Objects => _objects;

    /// <summary>Gets the captured schema names, in ordinal order.</summary>
    public IReadOnlyList<string> Schemas =>
        [.. _objects.Where(static item => item.Kind == PostgreSqlCatalogObjectKind.Schema).Select(static item => item.Schema)];

    /// <summary>Captures every schema except <c>information_schema</c> and the <c>pg_</c> system schemas.</summary>
    /// <param name="dataSource">The data source of the database to read.</param>
    /// <param name="ct">Cancels the reads.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="NpgsqlException">The database could not be read.</exception>
    public static async Task<PostgreSqlCatalogSnapshot> Capture(NpgsqlDataSource dataSource, CancellationToken ct) =>
        await Capture(dataSource, static _ => true, ct);

    /// <summary>
    /// Captures the schemas, other than <c>information_schema</c> and the <c>pg_</c> system schemas, that
    /// <paramref name="includeSchema"/> accepts, such as <c>name =&gt; name is "billing" or "catalog"</c>.
    /// </summary>
    /// <param name="dataSource">The data source of the database to read.</param>
    /// <param name="includeSchema">Selects the schemas to capture by name.</param>
    /// <param name="ct">Cancels the reads.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="NpgsqlException">The database could not be read.</exception>
    public static async Task<PostgreSqlCatalogSnapshot> Capture(NpgsqlDataSource dataSource, Func<string, bool> includeSchema, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(includeSchema);
        await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);

        // WHY: One repeatable-read transaction reads the schema names and the objects from the same catalog state.
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct).ConfigureAwait(false);
        var schemaNames = await PostgreSqlCatalogReader.ReadSchemaNames(connection, transaction, ct).ConfigureAwait(false);
        var schemas = schemaNames
            .Where(includeSchema)
            .ToArray();
        var objects = await PostgreSqlCatalogReader.ReadObjects(connection, transaction, schemas, ct).ConfigureAwait(false);
        objects.Sort(PostgreSqlCatalogDifferences.Compare);
        return new PostgreSqlCatalogSnapshot([.. objects]);
    }

    /// <summary>
    /// Returns a report of each object that is missing from this snapshot, unexpected in it, or changed, compared with
    /// <paramref name="expected"/>, or an empty string when the snapshots are equal.
    /// </summary>
    /// <param name="expected">The snapshot that this one should equal, such as one taken before a migration rehearsal.</param>
    /// <returns>The report, one object per entry, ordered by kind, schema, table, and name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expected"/> is <see langword="null"/>.</exception>
    public string DescribeDifferences(PostgreSqlCatalogSnapshot expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return PostgreSqlCatalogDifferences.Describe(expected._objects, _objects);
    }

    /// <summary>Fails with the difference report unless this snapshot equals <paramref name="expected"/>.</summary>
    /// <param name="expected">The snapshot that this one should equal.</param>
    /// <exception cref="ArgumentNullException"><paramref name="expected"/> is <see langword="null"/>.</exception>
    /// <exception cref="PostgreSqlCatalogMismatchException">The snapshots differ; the message lists every difference.</exception>
    public void AssertMatches(PostgreSqlCatalogSnapshot expected)
    {
        var report = DescribeDifferences(expected);
        if (report.Length != 0)
        {
            throw new PostgreSqlCatalogMismatchException(report);
        }
    }

    /// <inheritdoc />
    public bool Equals(PostgreSqlCatalogSnapshot? other) => other is not null && _objects.SequenceEqual(other._objects);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as PostgreSqlCatalogSnapshot);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in _objects)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}
