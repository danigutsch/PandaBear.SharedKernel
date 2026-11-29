using Microsoft.Extensions.Hosting;

namespace SharedKernel.AspNetCore.RateLimiting.Redis;

/// <summary>
/// Starts the first connection of the registered Redis store when the host starts, so the connection's budget runs before the first
/// request arrives. It never waits for the connection: a host starts the same with Redis down.
/// </summary>
/// <param name="store">The registered shared store; one that is not the Redis store of this package is left alone.</param>
internal sealed class RedisFirstConnectionStarter(ISharedFixedWindowStore store) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        (store as RedisSharedFixedWindowStore)?.StartConnecting();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
