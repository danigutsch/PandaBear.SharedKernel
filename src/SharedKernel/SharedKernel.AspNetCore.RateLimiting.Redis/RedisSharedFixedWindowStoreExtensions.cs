using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis;

/// <summary>Registers Redis as the shared fixed-window store that every replica of a host spends its rate-limit allowances from.</summary>
public static class RedisSharedFixedWindowStoreExtensions
{
    /// <summary>
    /// Registers the shared fixed-window telemetry and, when the named connection string is configured, a Redis store on a connection of
    /// its own, so the policies that <c>AddSharedRemoteIpFixedWindowPolicy</c> adds count in
    /// Redis.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The store starts connecting when the host starts, without holding the start back, or on its first decision in a host that was
    /// never started. It keeps reconnecting after a failure (<c>AbortOnConnectFail = false</c>), fails commands at once while it is
    /// disconnected (<c>BacklogPolicy.FailFast</c>), and waits at most 250 milliseconds for the answer to a decision; the policy then falls
    /// back to the process-local allowance. The registration adds no health check, so a Redis outage degrades the quotas instead of
    /// taking every replica out of service. Without the connection string, such as in a test host, the host has no store and the shared
    /// policies stay process-local.
    /// </para>
    /// <para>
    /// The first connection is not part of the 250 milliseconds. It has the connect timeout of the connection string
    /// (<c>connectTimeout</c>, 5 seconds by default) as a budget of its own, counted from the moment the connection starts. A decision
    /// that arrives inside the budget waits for the connection and is counted in Redis, so a slow first connection is neither a fallback
    /// nor a reported outage. When the budget ends without a connection, the waiting decisions and every later one fall back at once and
    /// the outage is reported. Lower <c>connectTimeout</c> to bound how long a request can wait while a new replica has no Redis.
    /// </para>
    /// <para>
    /// The connection string is read from <c>ConnectionStrings:{connectionName}</c>, as an Aspire Redis resource provides it, in the
    /// StackExchange.Redis format. Every key starts with <paramref name="keyPrefix"/>, so applications and environments that share one
    /// Redis count apart. The connection is not the one an Aspire Redis client integration registers, so its other settings, such as a
    /// command backlog or a readiness check, stay as they are.
    /// </para>
    /// </remarks>
    /// <typeparam name="TBuilder">The host builder type.</typeparam>
    /// <param name="builder">The host builder.</param>
    /// <param name="connectionName">The name of the Redis connection string, such as an Aspire cache resource.</param>
    /// <param name="keyPrefix">The application-owned prefix of every key, such as <c>myapp:rate-limit:</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="connectionName"/> or <paramref name="keyPrefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="connectionName"/> or <paramref name="keyPrefix"/> is empty or white-space, or the connection string is not a
    /// StackExchange.Redis connection string.
    /// </exception>
    public static TBuilder AddRedisSharedFixedWindowStore<TBuilder>(this TBuilder builder, string connectionName, string keyPrefix)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPrefix);

        builder.Services.AddSharedFixedWindowRateLimiting();
        var connectionString = builder.Configuration.GetConnectionString(connectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return builder;
        }

        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddSingleton<ISharedFixedWindowStore>(services =>
            new RedisSharedFixedWindowStore(options, keyPrefix, services.GetRequiredService<TimeProvider>()));
        builder.Services.AddHostedService<RedisFirstConnectionStarter>();
        return builder;
    }
}
