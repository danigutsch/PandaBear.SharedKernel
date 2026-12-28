using System.Diagnostics.CodeAnalysis;
using Npgsql;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>Builds the one connection of the listener and subscribes it to its channels.</summary>
internal static class ChangeListenerConnection
{
    /// <summary>Creates the data source of the listener from validated options.</summary>
    /// <param name="options">The validated options.</param>
    /// <returns>A data source without a pool and with a keepalive.</returns>
    public static NpgsqlDataSource CreateDataSource(PostgreSqlChangeSignalOptions options)
    {
        // WHY: The connection only waits, so nothing but a keepalive notices that it died; and it is the only connection, so a pool would keep nothing.
        var connectionString = options.ParseConnectionString();
        connectionString.KeepAlive = (int)Math.Ceiling(options.Keepalive.TotalSeconds);
        connectionString.Pooling = false;
        return new NpgsqlDataSourceBuilder(connectionString.ConnectionString).Build();
    }

    /// <summary>Subscribes the connection to every channel.</summary>
    /// <param name="connection">The open connection.</param>
    /// <param name="channels">The validated channel names.</param>
    /// <param name="ct">The cancellation token.</param>
    [SuppressMessage(RuleCategories.Security, RuleIds.CA2100, Justification = "LISTEN takes no parameter; the channel is a validated identifier and is quoted.")]
    public static async Task Listen(NpgsqlConnection connection, IReadOnlyList<string> channels, CancellationToken ct)
    {
        foreach (var channel in channels)
        {
            var command = new NpgsqlCommand($"LISTEN \"{channel}\"", connection);
            await using (command.ConfigureAwait(false))
            {
                _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }
    }
}
