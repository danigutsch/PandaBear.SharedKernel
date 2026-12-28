namespace SharedKernel.Npgsql.Tests;

/// <summary>A migration that ignores the unpooled connection string and keeps its session open in a pool until the test ends.</summary>
internal sealed class PooledSessionLeak : IAsyncDisposable
{
    private NpgsqlDataSource? _dataSource;

    /// <summary>Creates public.lease_owned_table with the given value through a pooled data source that stays open.</summary>
    public async Task Migrate(string connectionString, string value, CancellationToken ct)
    {
        _dataSource = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = true }.ConnectionString);
        await PostgreSqlTestServerFixtureTestQueries.CreateOwnedTable(_dataSource, value, ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_dataSource is not null)
        {
            await _dataSource.DisposeAsync();
        }
    }
}
