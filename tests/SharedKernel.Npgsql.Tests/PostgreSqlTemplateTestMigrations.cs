namespace SharedKernel.Npgsql.Tests;

/// <summary>Stand-ins for the migrations of a template database and for a test that changes its copy.</summary>
internal static class PostgreSqlTemplateTestMigrations
{
    /// <summary>Creates public.lease_owned_table with the given value through a data source that is disposed afterwards.</summary>
    public static async Task Migrate(string connectionString, string value, CancellationToken ct)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await PostgreSqlTestServerFixtureTestQueries.CreateOwnedTable(dataSource, value, ct);
    }

    /// <summary>Replaces the value stored in public.lease_owned_table of the data source's database.</summary>
    public static async Task Update(NpgsqlDataSource dataSource, string value, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("UPDATE public.lease_owned_table SET value = @value;");
        command.Parameters.AddWithValue("value", value);
        _ = await command.ExecuteNonQueryAsync(ct);
    }
}
