using SharedKernel.IntegrationTesting;

namespace SharedKernel.Redis.Testing;

/// <summary>
/// Resolves the Redis server that an assembly's tests use: the one another process owns when
/// <see cref="RedisTestServer.ConnectionStringVariable"/> is set, otherwise one that this source starts on its first demand. Disposing
/// the source stops only a server that it started.
/// </summary>
internal sealed class RedisTestServerSource : IAsyncDisposable
{
    private readonly OnDemandResource<string?> _borrowed;
    private readonly OnDemandResource<StartedRedisTestServer> _owned;

    /// <summary>Creates a source that starts its own server with <paramref name="start"/>.</summary>
    /// <param name="start">
    /// Starts the server. It receives a token that disposal cancels while the start is pending, and the first demand runs it
    /// synchronously on the demanding thread, so a testing builder that it creates finds the caller's DCP metadata.
    /// </param>
    /// <param name="readEnvironment">
    /// Reads an environment variable; the process environment when it is <see langword="null"/>. Tests supply their own so that they never
    /// change a process-wide variable.
    /// </param>
    internal RedisTestServerSource(Func<CancellationToken, Task<StartedRedisTestServer>> start, Func<string, string?>? readEnvironment = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        var read = readEnvironment ?? Environment.GetEnvironmentVariable;
        _borrowed = new OnDemandResource<string?>(_ => Task.FromResult(RedisTestServer.Borrowed(read)));
        _owned = new OnDemandResource<StartedRedisTestServer>(start);
    }

    /// <summary>Gets the connection string of the server, starting one first when no owner supplied one.</summary>
    /// <param name="ct">Abandons only this caller's wait; it never cancels the shared start.</param>
    /// <returns>The connection string. A malformed variable and a failed start are cached: the failure reaches every later caller without another wait.</returns>
    /// <exception cref="InvalidOperationException">The variable is set but is no Redis connection string.</exception>
    internal async Task<string> GetConnectionString(CancellationToken ct)
    {
        if (await _borrowed.Get(ct).ConfigureAwait(false) is { } borrowed)
        {
            return borrowed;
        }

        var owned = await _owned.Get(ct).ConfigureAwait(false);
        return owned.ConnectionString;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _borrowed.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await _owned.DisposeAsync().ConfigureAwait(false);
        }
    }
}
