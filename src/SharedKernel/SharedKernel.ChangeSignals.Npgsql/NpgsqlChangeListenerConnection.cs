using System.Diagnostics.CodeAnalysis;
using Npgsql;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>The connection of the listener on Npgsql: one connection at a time, subscribed to the channels with <c>LISTEN</c>.</summary>
internal sealed class NpgsqlChangeListenerConnection : IChangeListenerConnection
{
    private readonly string[] channels;
    private readonly NpgsqlDataSource dataSource;
    private NpgsqlConnection? connection;

    /// <summary>Creates the data source of the listener, without a pool and with a keepalive. Nothing connects yet.</summary>
    /// <param name="options">The validated options.</param>
    public NpgsqlChangeListenerConnection(PostgreSqlChangeSignalOptions options)
    {
        // WHY: The connection only waits, so nothing but a keepalive notices that it died; and it is the only connection, so a pool would keep nothing.
        var connectionString = options.ParseConnectionString();
        connectionString.KeepAlive = (int)Math.Ceiling(options.Keepalive.TotalSeconds);
        connectionString.Pooling = false;
        channels = [.. options.Channels];
        dataSource = new NpgsqlDataSourceBuilder(connectionString.ConnectionString).Build();
    }

    /// <inheritdoc />
    [SuppressMessage(RuleCategories.Security, RuleIds.CA2100, Justification = "LISTEN takes no parameter; the channel is a validated identifier and is quoted.")]
    public async Task Open(Action<string, string> notice, CancellationToken ct)
    {
        var opened = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        connection = opened;
        opened.Notification += (_, received) => notice(received.Channel, received.Payload);
        foreach (var channel in channels)
        {
            var command = new NpgsqlCommand($"LISTEN \"{channel}\"", opened);
            await using (command.ConfigureAwait(false))
            {
                _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    public async Task Wait(TimeSpan timeout, CancellationToken ct)
    {
        var open = connection ?? throw new InvalidOperationException("The connection is not open.");
        _ = await open.WaitAsync(timeout, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask Close()
    {
        var open = connection;
        connection = null;
        if (open is not null)
        {
            await open.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public void Dispose() => dataSource.Dispose();
}
