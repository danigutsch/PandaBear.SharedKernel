namespace SharedKernel.Npgsql.Tests;

/// <summary>Runs setup SQL and finds the captured objects of the catalog snapshot tests.</summary>
internal static class PostgreSqlCatalogSnapshotTestHelpers
{
    /// <summary>Returns the definition of the one captured object of <paramref name="kind"/> with the given table and name.</summary>
    public static string Definition(PostgreSqlCatalogSnapshot snapshot, PostgreSqlCatalogObjectKind kind, string? table, string? name) =>
        snapshot.Objects.Single(item => item.Kind == kind && item.Table == table && item.Name == name).Definition;

    /// <summary>Runs <paramref name="sql"/> on <paramref name="dataSource"/>.</summary>
    public static async Task Execute(NpgsqlDataSource dataSource, string sql, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(sql);
        _ = await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Returns the single value that <paramref name="sql"/> selects on <paramref name="dataSource"/>.</summary>
    public static async Task<T> Scalar<T>(NpgsqlDataSource dataSource, string sql, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(sql);
        return (T)(await command.ExecuteScalarAsync(ct))!;
    }
}
