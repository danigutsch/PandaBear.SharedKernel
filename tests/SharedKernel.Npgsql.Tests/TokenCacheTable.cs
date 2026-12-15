using SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

namespace SharedKernel.Npgsql.Tests;

/// <summary>A token cache table of the distributed cache layout in the test database, with direct reads and writes for the tests.</summary>
/// <param name="dataSource">The data source of the test database.</param>
internal sealed class TokenCacheTable(NpgsqlDataSource dataSource)
{
    /// <summary>Cuts a timestamp to whole seconds, the precision the cache keeps.</summary>
    /// <param name="value">The timestamp.</param>
    /// <returns>The timestamp without its fraction of a second.</returns>
    public static DateTimeOffset Truncated(DateTimeOffset value) => DateTimeOffset.FromUnixTimeSeconds(value.ToUnixTimeSeconds());

    /// <summary>Creates the <c>bff.tickets</c> table and the concurrency component for it.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The component for the new table.</returns>
    public async Task<PostgreSqlUserTokenCacheConcurrency> Create(CancellationToken ct)
    {
        await using var create = dataSource.CreateCommand(
            """
            CREATE SCHEMA bff;
            CREATE TABLE bff.tickets (
                id text PRIMARY KEY,
                value bytea NOT NULL,
                expiresattime timestamptz NOT NULL,
                slidingexpirationinseconds bigint NULL,
                absoluteexpiration timestamptz NULL
            );
            """);
        await create.ExecuteNonQueryAsync(ct);
        return new PostgreSqlUserTokenCacheConcurrency(dataSource, "bff", "tickets");
    }

    /// <summary>Inserts an entry whose absolute expiration equals its expiry.</summary>
    /// <param name="key">The entry key.</param>
    /// <param name="value">The protected bytes.</param>
    /// <param name="expiresAt">The expiry.</param>
    /// <param name="sliding">The sliding expiration in seconds, or <see langword="null"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task Insert(string key, byte[] value, DateTimeOffset expiresAt, long? sliding, CancellationToken ct)
    {
        await using var insert = dataSource.CreateCommand(
            "INSERT INTO bff.tickets (id, value, expiresattime, slidingexpirationinseconds, absoluteexpiration) VALUES ($1, $2, $3, $4, $3)");
        insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = key });
        insert.Parameters.Add(new NpgsqlParameter<byte[]> { TypedValue = value });
        insert.Parameters.Add(new NpgsqlParameter<DateTimeOffset> { TypedValue = expiresAt.ToUniversalTime() });
        insert.Parameters.Add(new NpgsqlParameter<long?> { TypedValue = sliding });
        await insert.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Reads an entry.</summary>
    /// <param name="key">The entry key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The entry, or <see langword="null"/> when no row has the key.</returns>
    public async Task<(byte[] Value, DateTimeOffset ExpiresAt, DateTimeOffset AbsoluteExpiration, bool HasSliding)?> Read(string key, CancellationToken ct)
    {
        await using var read = dataSource.CreateCommand(
            "SELECT value, expiresattime, absoluteexpiration, slidingexpirationinseconds FROM bff.tickets WHERE id = $1");
        read.Parameters.Add(new NpgsqlParameter<string> { TypedValue = key });
        await using var reader = await read.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        return (
            await reader.GetFieldValueAsync<byte[]>(0, ct),
            await reader.GetFieldValueAsync<DateTimeOffset>(1, ct),
            await reader.GetFieldValueAsync<DateTimeOffset>(2, ct),
            !await reader.IsDBNullAsync(3, ct));
    }
}
