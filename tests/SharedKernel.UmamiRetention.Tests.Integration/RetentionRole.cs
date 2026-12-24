using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>A database role with only the rights that the tool README lists, dropped again with what it owns.</summary>
internal sealed class RetentionRole : IAsyncDisposable
{
    private readonly NpgsqlDataSource _owner;
    private readonly string _name;

    private RetentionRole(NpgsqlDataSource owner, string name, NpgsqlDataSource dataSource)
    {
        _owner = owner;
        _name = name;
        DataSource = dataSource;
    }

    /// <summary>Gets a data source that signs in as the role.</summary>
    public NpgsqlDataSource DataSource { get; }

    /// <summary>Creates the role on the server of <paramref name="owner"/>.</summary>
    public static async Task<RetentionRole> Create(NpgsqlDataSource owner, string connectionString, CancellationToken ct)
    {
        var name = "retention_" + Guid.NewGuid().ToString("N");
        var password = Guid.NewGuid().ToString("N");
        var settings = new NpgsqlConnectionStringBuilder(connectionString) { Username = name, Password = password };
        await Execute(
            owner,
            $"""
            create role {name} login password '{password}';
            grant create on database "{settings.Database}" to {name};
            grant usage on schema public to {name};
            grant select, delete on website_event, session, event_data, session_data, session_link, revenue, heatmap_event, session_replay, session_replay_saved to {name};
            """,
            ct);
        return new RetentionRole(owner, name, NpgsqlDataSource.Create(settings));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await DataSource.DisposeAsync();
        await Execute(_owner, $"drop owned by {_name} cascade; drop role {_name};", CancellationToken.None);
    }

    [SuppressMessage(RuleCategories.Security, RuleIds.CA2100, Justification = "The role name and password are fixed prefixes and Guid.NewGuid().ToString(\"N\").")]
    private static async Task Execute(NpgsqlDataSource dataSource, string sql, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync(ct);
    }
}
