using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>Builds a host with the Redis store registration and exposes what it registered.</summary>
internal sealed class RedisStoreHost : IAsyncDisposable
{
    /// <summary>The connection name the host reads, as an Aspire cache resource is read.</summary>
    public const string ConnectionName = "cache";

    private readonly IHost _host;
    private readonly RecordingLoggerProvider _logs = new();
    private bool _started;

    /// <summary>Builds the host, with a connection string for the store when one is given.</summary>
    /// <param name="connectionString">The connection string, or <see langword="null"/> for a host without one.</param>
    /// <param name="keyPrefix">The key prefix of the store.</param>
    /// <param name="configure">Configures the host builder further before it is built.</param>
    public RedisStoreHost(string? connectionString, string keyPrefix = "sharedkernel-tests:", Action<HostApplicationBuilder>? configure = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection([new($"ConnectionStrings:{ConnectionName}", connectionString)]);
        builder.Services.AddLogging(logging => logging.AddProvider(_logs));
        builder.AddRedisSharedFixedWindowStore(ConnectionName, keyPrefix);
        configure?.Invoke(builder);
        _host = builder.Build();
    }

    /// <summary>Gets the services of the host.</summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>Gets the registered store, or <see langword="null"/> when the host has none.</summary>
    public ISharedFixedWindowStore? Store => _host.Services.GetService<ISharedFixedWindowStore>();

    /// <summary>Gets what the host logged.</summary>
    public IReadOnlyList<RecordedLog> Logs => _logs.Records;

    /// <summary>Gets the names of the registered health checks.</summary>
    public IReadOnlyList<string> HealthCheckNames =>
        [.. _host.Services.GetService<IOptions<HealthCheckServiceOptions>>()?.Value.Registrations.Select(static registration => registration.Name) ?? []];

    /// <summary>Starts the host, as an application does before it serves requests.</summary>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>A task that completes when the host started.</returns>
    public async Task Start(CancellationToken ct)
    {
        await _host.StartAsync(ct);
        _started = true;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_started)
        {
            await _host.StopAsync(CancellationToken.None);
        }

        if (_host is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync();
        }
        else
        {
            _host.Dispose();
        }

        _logs.Dispose();
    }
}
