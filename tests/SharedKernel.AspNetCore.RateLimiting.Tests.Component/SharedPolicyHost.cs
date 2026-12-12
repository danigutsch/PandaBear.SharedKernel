using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>
/// One replica of a host: the ASP.NET Core rate-limiting middleware in front of an endpoint that requires the shared remote-IP policy
/// <see cref="PolicyName"/>, run in process without a server. Several hosts given the same store behave as replicas sharing Redis.
/// </summary>
internal sealed class SharedPolicyHost : IAsyncDisposable
{
    /// <summary>The policy name the endpoint requires.</summary>
    public const string PolicyName = "visitors";

    private readonly ServiceProvider _provider;
    private readonly RequestDelegate _pipeline;
    private readonly Endpoint _endpoint = new(
        requestDelegate: null,
        new EndpointMetadataCollection(new EnableRateLimitingAttribute(PolicyName)),
        displayName: PolicyName);

    /// <summary>Builds the host.</summary>
    /// <param name="store">The shared store, or <see langword="null"/> for a host without one.</param>
    /// <param name="permitLimit">The permits each window allows a client.</param>
    /// <param name="registerSharedRateLimiting">Whether the host calls <c>AddSharedFixedWindowRateLimiting</c>.</param>
    /// <param name="addPolicy">
    /// Adds the policy <see cref="PolicyName"/>; the shared remote-IP policy with <paramref name="permitLimit"/> a minute when it is
    /// <see langword="null"/>.
    /// </param>
    public SharedPolicyHost(
        ISharedFixedWindowStore? store, int permitLimit = 2, bool registerSharedRateLimiting = true, Action<RateLimiterOptions>? addPolicy = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IMeterFactory>(Meters);
        services.AddSingleton<ILogger<SharedFixedWindowTelemetry>>(Logger);
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Production });
        services.AddRateLimiter(options =>
        {
            if (addPolicy is null)
            {
                options.AddSharedRemoteIpFixedWindowPolicy(PolicyName, permitLimit, TimeSpan.FromMinutes(1));
            }
            else
            {
                addPolicy(options);
            }

            options.UseNoStoreRetryAfterRejection();
        });
        if (registerSharedRateLimiting)
        {
            services.AddSharedFixedWindowRateLimiting();
        }

        if (store is not null)
        {
            services.AddSingleton(store);
        }

        _provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(_provider);
        app.UseRateLimiter();
        app.Run(static _ => Task.CompletedTask);
        _pipeline = app.Build();
    }

    /// <summary>Gets the collector of the meters the host creates.</summary>
    public MeterCollector Meters { get; } = new();

    /// <summary>Gets the logger of the shared fixed-window telemetry.</summary>
    public RecordingLogger<SharedFixedWindowTelemetry> Logger { get; } = new();

    /// <summary>Sends a request from the given client address to the rate-limited endpoint.</summary>
    /// <param name="clientAddress">The client address, or <see langword="null"/> for a request without one.</param>
    /// <returns>The response.</returns>
    public async Task<HttpResponse> Send(string? clientAddress)
    {
        var context = new DefaultHttpContext { RequestServices = _provider };
        context.Connection.RemoteIpAddress = clientAddress is null ? null : IPAddress.Parse(clientAddress);
        context.SetEndpoint(_endpoint);
        await _pipeline(context);
        return context.Response;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        Meters.Dispose();
    }
}
