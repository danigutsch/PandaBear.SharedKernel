namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>Reads the PostgreSQL catalog rows that describe the event-sourcing tables of one schema.</summary>
internal static class PostgreSqlEventSourcingCatalog
{
    private const string ColumnsQuery = """
        SELECT table_name || '.' || column_name || ':' || data_type || ':' || is_nullable || ':' || is_identity
        FROM information_schema.columns
        WHERE table_schema = @schema
        ORDER BY table_name, ordinal_position
        """;

    private const string ConstraintsQuery = """
        SELECT relation.relname || ':' || pg_catalog.pg_get_constraintdef(definition.oid, false)
        FROM pg_catalog.pg_constraint AS definition
        JOIN pg_catalog.pg_class AS relation ON relation.oid = definition.conrelid
        JOIN pg_catalog.pg_namespace AS owner ON owner.oid = relation.relnamespace
        WHERE owner.nspname = @schema
        ORDER BY 1
        """;

    /// <summary>Returns each column of the schema as table, column, type, nullability and identity, in table and column order.</summary>
    public static async Task<string[]> ReadColumns(NpgsqlDataSource dataSource, string schema, CancellationToken ct) =>
        await Read(dataSource, ColumnsQuery, schema, ct);

    /// <summary>Returns each constraint of the schema as its table and definition, in ordinal order.</summary>
    public static async Task<string[]> ReadConstraints(NpgsqlDataSource dataSource, string schema, CancellationToken ct) =>
        await Read(dataSource, ConstraintsQuery, schema, ct);

    private static async Task<string[]> Read(NpgsqlDataSource dataSource, string query, string schema, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(query);
        command.Parameters.AddWithValue("schema", schema);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(reader.GetString(0));
        }

        return [.. rows];
    }
}
