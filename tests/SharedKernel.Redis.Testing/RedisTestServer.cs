using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using SharedKernel.IntegrationTesting;
using StackExchange.Redis;

namespace SharedKernel.Redis.Testing;

/// <summary>
/// Knows how the Redis test server that test assemblies share is composed, borrowed from the process that owns it, and started. The
/// assembly fixtures and the shared test-services host call it, so they cannot drift apart.
/// </summary>
internal static class RedisTestServer
{
    /// <summary>Names the environment variable that carries the connection string of a Redis server another process owns.</summary>
    internal const string ConnectionStringVariable = "SHAREDKERNEL_TESTING_REDIS_CONNECTION_STRING";

    /// <summary>The name of the Redis server resource.</summary>
    internal const string ResourceName = "redis";

    /// <summary>Reads the connection string of a Redis server that another process owns.</summary>
    /// <param name="readEnvironment">Reads an environment variable; returns <see langword="null"/> when it is not set.</param>
    /// <returns>
    /// The connection string without surrounding whitespace, or <see langword="null"/> when the variable is not set or blank, which means
    /// that the caller starts a server of its own on demand.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the variable is set but is not a Redis connection string with an endpoint. A set variable always borrows or fails; it
    /// never falls back to an owned server, which would hide a broken owner and start a second container. The message names the variable
    /// and never repeats its value, which carries the owner's password.
    /// </exception>
    internal static string? Borrowed(Func<string, string?> readEnvironment)
    {
        ArgumentNullException.ThrowIfNull(readEnvironment);
        var value = readEnvironment(ConnectionStringVariable)?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return HasEndpoint(value)
            ? value
            : throw new InvalidOperationException($"The environment variable {ConnectionStringVariable} does not contain a Redis connection string with an endpoint.");
    }

    /// <summary>Adds the server to <paramref name="builder"/>, so an owner can start it together with the other shared services.</summary>
    /// <param name="builder">The builder.</param>
    /// <returns>The server resource builder.</returns>
    internal static IResourceBuilder<RedisResource> Add(IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddRedis(ResourceName);
    }

    /// <summary>Composes the server on <paramref name="builder"/>, starts it and waits until it is healthy.</summary>
    /// <param name="builder">
    /// A testing builder that was created from an assembly that references Aspire.Hosting.AppHost, on the synchronous call path of this call,
    /// because Aspire finds its DCP metadata by walking the call stack.
    /// </param>
    /// <param name="ct">Cancels the start; a timeout of its own bounds the startup.</param>
    /// <returns>The started server. Disposing it stops the container.</returns>
    internal static async Task<StartedRedisTestServer> Start(IDistributedApplicationTestingBuilder builder, CancellationToken ct)
    {
        _ = Add(builder);

        var app = await AspireTestApplication.Start(builder, [ResourceName], resourceStartupTimeout: null, ct).ConfigureAwait(false);
        try
        {
            var connectionString = await app.GetConnectionString(ResourceName, ct).ConfigureAwait(false);
            return new StartedRedisTestServer(connectionString, app.DisposeAsync);
        }
        catch (Exception startFailure)
        {
            try
            {
                await app.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException("The Redis test server did not start, and stopping it failed too.", startFailure, cleanupFailure);
            }

            throw;
        }
    }

    private static bool HasEndpoint(string connectionString)
    {
        try
        {
            return ConfigurationOptions.Parse(connectionString).EndPoints.Count > 0;
        }
        catch (ArgumentException)
        {
            // The parser's message may repeat a part of the value, so it is dropped rather than wrapped.
            return false;
        }
    }
}
