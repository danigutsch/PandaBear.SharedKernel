using Npgsql;
using NpgsqlTypes;

namespace SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

/// <summary>
/// Compares exact protected values in the PostgreSQL distributed cache table before replacing or removing a token entry. The table
/// has the layout of the PostgreSQL distributed cache: <c>id</c>, <c>value</c>, <c>expiresattime</c>, <c>absoluteexpiration</c> and
/// <c>slidingexpirationinseconds</c>.
/// </summary>
public sealed class PostgreSqlUserTokenCacheConcurrency : IUserTokenCacheConcurrency
{
    private readonly NpgsqlDataSource dataSource;
    private readonly string replaceSql;
    private readonly string removeSql;

    /// <summary>Creates the adapter.</summary>
    /// <param name="dataSource">The dedicated data source for conditional token cache mutations; see <see cref="PostgreSqlBffDataSources.CreateTokenCache"/>.</param>
    /// <param name="schema">The schema of the cache table.</param>
    /// <param name="table">The cache table that holds the token entries.</param>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="schema"/> or <paramref name="table"/> is blank or longer than 63 UTF-8 bytes.</exception>
    public PostgreSqlUserTokenCacheConcurrency(NpgsqlDataSource dataSource, string schema, string table)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
        using var names = new NpgsqlCommandBuilder();
        var cache = $"{Quote(names, schema, nameof(schema))}.{Quote(names, table, nameof(table))}";

        // WHY: Lock the matched entry before checking expiration so a wait cannot revive an elapsed entry.
        replaceSql = $"""
            WITH expected_entry AS MATERIALIZED (
                SELECT id, expiresattime
                FROM {cache}
                WHERE id = $1 AND value = $2
                FOR NO KEY UPDATE
            )
            UPDATE {cache} AS cache
            SET value = $3,
                expiresattime = $4,
                absoluteexpiration = $4,
                slidingexpirationinseconds = NULL
            FROM expected_entry
            WHERE cache.id = expected_entry.id
              AND LEAST(expected_entry.expiresattime, $4) > pg_catalog.clock_timestamp();
            """;
        removeSql = $"""
            DELETE FROM {cache}
            WHERE id = $1 AND value = $2;
            """;
    }

    /// <inheritdoc />
    public async Task<bool> TryReplace(
        string key,
        ReadOnlyMemory<byte> expectedValue,
        ReadOnlyMemory<byte> replacement,
        DateTimeOffset expiresAt,
        CancellationToken ct)
    {
        using var command = dataSource.CreateCommand(replaceSql);
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = key });
        command.Parameters.Add(new NpgsqlParameter<ReadOnlyMemory<byte>> { NpgsqlDbType = NpgsqlDbType.Bytea, TypedValue = expectedValue });
        command.Parameters.Add(new NpgsqlParameter<ReadOnlyMemory<byte>> { NpgsqlDbType = NpgsqlDbType.Bytea, TypedValue = replacement });
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset> { TypedValue = expiresAt.ToUniversalTime() });
        return await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<bool> TryRemove(string key, ReadOnlyMemory<byte> expectedValue, CancellationToken ct)
    {
        using var command = dataSource.CreateCommand(removeSql);
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = key });
        command.Parameters.Add(new NpgsqlParameter<ReadOnlyMemory<byte>> { NpgsqlDbType = NpgsqlDbType.Bytea, TypedValue = expectedValue });
        return await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    private static string Quote(NpgsqlCommandBuilder names, string identifier, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier, parameterName);
        if (System.Text.Encoding.UTF8.GetByteCount(identifier) > 63 || identifier.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A PostgreSQL identifier has at most 63 UTF-8 bytes and contains no NUL.", parameterName);
        }

        return names.QuoteIdentifier(identifier);
    }
}
