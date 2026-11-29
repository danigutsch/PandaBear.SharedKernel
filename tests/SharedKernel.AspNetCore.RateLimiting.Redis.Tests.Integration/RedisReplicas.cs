using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>
/// Two Redis stores on separate connections to the shared test server, as two replicas hold them, under a key prefix no other test uses,
/// and a third connection that inspects the keys.
/// </summary>
internal sealed class RedisReplicas : IAsyncDisposable
{
    private readonly ConnectionMultiplexer _firstConnection;
    private readonly ConnectionMultiplexer _secondConnection;
    private readonly ConnectionMultiplexer _inspection;

    private RedisReplicas(ConnectionMultiplexer firstConnection, ConnectionMultiplexer secondConnection, ConnectionMultiplexer inspection)
    {
        _firstConnection = firstConnection;
        _secondConnection = secondConnection;
        _inspection = inspection;
        First = new RedisSharedFixedWindowStore(firstConnection, KeyPrefix, TimeProvider.System);
        Second = new RedisSharedFixedWindowStore(secondConnection, KeyPrefix, TimeProvider.System);
    }

    /// <summary>Gets the key prefix of both stores.</summary>
    public string KeyPrefix { get; } = NewKeyPrefix();

    /// <summary>Gets the store of the first replica.</summary>
    public RedisSharedFixedWindowStore First { get; }

    /// <summary>Gets the store of the second replica.</summary>
    public RedisSharedFixedWindowStore Second { get; }

    /// <summary>Gets a database on a connection of its own, to inspect what the stores wrote.</summary>
    public IDatabase Inspection => _inspection.GetDatabase();

    /// <summary>Connects both replicas and the inspection to the given Redis connection string.</summary>
    /// <param name="connectionString">The connection string of the shared test server.</param>
    /// <returns>The connected replicas.</returns>
    public static async Task<RedisReplicas> Connect(string connectionString)
    {
        List<ConnectionMultiplexer> connections = [];
        try
        {
            for (var index = 0; index < 3; index++)
            {
                connections.Add(await ConnectionMultiplexer.ConnectAsync(connectionString));
            }

            return new RedisReplicas(connections[0], connections[1], connections[2]);
        }
        catch
        {
            foreach (var connection in connections)
            {
                await connection.DisposeAsync();
            }

            throw;
        }
    }

    /// <summary>Returns a key prefix no other test uses.</summary>
    /// <returns>The prefix, ending with a colon.</returns>
    public static string NewKeyPrefix() => $"sharedkernel-tests:{Guid.CreateVersion7():N}:";

    /// <summary>Returns every key under <see cref="KeyPrefix"/>.</summary>
    /// <returns>The keys.</returns>
    public IReadOnlyList<string> Keys()
    {
        var server = _inspection.GetServers().ShouldHaveSingleItem("the test server is one Redis instance");
        return [.. server.Keys(pattern: KeyPrefix + "*").Select(static key => key.ToString())];
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _firstConnection.DisposeAsync();
        await _secondConnection.DisposeAsync();
        await _inspection.DisposeAsync();
    }
}
