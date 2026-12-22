namespace SharedKernel.Npgsql.Tests;

/// <summary>Queries that report details of a PostgreSQL session.</summary>
internal static class PostgreSqlSessionQueries
{
    /// <summary>Returns the current database name and user of a session opened from the data source.</summary>
    public static async Task<(string Database, string User)> GetSession(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("SELECT current_database(), current_user;");
        await using var reader = await command.ExecuteReaderAsync(ct);
        var hasRow = await reader.ReadAsync(ct);
        hasRow.ShouldBeTrue("the session query returns exactly one row");
        return (reader.GetString(0), reader.GetString(1));
    }

    /// <summary>Returns the application name that the server records for a session opened from the data source.</summary>
    public static async Task<string?> GetApplicationName(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("SELECT application_name FROM pg_stat_activity WHERE pid = pg_backend_pid();");
        return (string?)await command.ExecuteScalarAsync(ct);
    }

    /// <summary>Counts the server connections to a database, seen from a session of another database.</summary>
    public static async Task<long> CountConnections(NpgsqlDataSource dataSource, string databaseName, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = @database;");
        command.Parameters.AddWithValue("database", databaseName);
        var count = await command.ExecuteScalarAsync(ct);
        return (long)count.ShouldNotBeNull();
    }
}
