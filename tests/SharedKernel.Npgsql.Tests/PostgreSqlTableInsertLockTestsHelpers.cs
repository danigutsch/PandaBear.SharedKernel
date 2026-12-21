namespace SharedKernel.Npgsql.Tests;

/// <summary>Statements that the table lock tests run against a small table.</summary>
internal static class PostgreSqlTableInsertLockTestsHelpers
{
    /// <summary>Creates the table in the public schema.</summary>
    public static async Task CreateTable(NpgsqlDataSource dataSource, string table, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand($"CREATE TABLE public.{table} (id integer PRIMARY KEY GENERATED ALWAYS AS IDENTITY, name text NOT NULL);");
        _ = await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Inserts one row on a pooled connection; the task stays pending while a lock blocks the insert.</summary>
    public static async Task Insert(NpgsqlDataSource dataSource, string table, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand($"INSERT INTO public.{table} (name) VALUES ('x');");
        _ = await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Counts the rows of the table.</summary>
    public static async Task<long> Count(NpgsqlDataSource dataSource, string table, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand($"SELECT count(*) FROM public.{table};");
        var count = await command.ExecuteScalarAsync(ct);
        return (long)(count ?? throw new InvalidOperationException("The query returned no value."));
    }
}
