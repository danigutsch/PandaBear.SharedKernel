namespace SharedKernel.ChangeSignals.Npgsql.Tests.Integration;

/// <summary>The table of the tests, named in mixed case the way Entity Framework Core names tables and columns.</summary>
internal static class RunsTable
{
    /// <summary>The SQL that creates the table <c>Runs</c> with the nullable text column <c>RunId</c>.</summary>
    public const string CreateSql = """CREATE TABLE "Runs" ("Id" bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, "RunId" text NULL, "Note" text NOT NULL DEFAULT '');""";

    /// <summary>Creates the table and the triggers that notify the channel <c>runs</c> with the key <c>RunId</c>, the way a migration does: as one SQL text.</summary>
    /// <param name="dataSource">The database of the test.</param>
    /// <param name="ct">The token of the test.</param>
    /// <param name="maxDistinctKeys">The distinct-key limit of the triggers.</param>
    /// <returns>A task that ends when the table exists.</returns>
    public static async Task Create(NpgsqlDataSource dataSource, CancellationToken ct, int maxDistinctKeys = PostgreSqlChangeTriggers.DefaultMaxDistinctKeys)
    {
        await using var command = dataSource.CreateCommand(
            CreateSql + PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId", maxDistinctKeys: maxDistinctKeys));
        _ = await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Counts the triggers and functions in the database whose names end in <c>_notify</c>.</summary>
    /// <param name="dataSource">The database of the test.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The number of triggers and the number of functions.</returns>
    public static async Task<(long Triggers, long Functions)> CountNotifyObjects(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT (SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname LIKE '%\_notify'),
                   (SELECT count(*) FROM pg_proc WHERE proname LIKE '%\_notify' AND pronamespace <> 'pg_catalog'::regnamespace);
            """);
        await using var reader = await command.ExecuteReaderAsync(ct);
        _ = await reader.ReadAsync(ct);
        return (reader.GetInt64(0), reader.GetInt64(1));
    }
}
