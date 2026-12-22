using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>
/// One replica of a host that counts the shared remote-IP policy <see cref="PolicyName"/> in Redis: the ASP.NET Core rate-limiting
/// middleware in front of an endpoint that requires the policy, run in process without a server.
/// </summary>
internal sealed class RedisPolicyReplica : IAsyncDisposable
{
    /// <summary>The policy name the endpoint requires.</summary>
    public const string PolicyName = "visitors";

    private readonly RedisStoreHost _host;
    private readonly RequestDelegate _pipeline;
    private readonly Endpoint _endpoint = new(null, new EndpointMetadataCollection(new EnableRateLimitingAttribute(PolicyName)), PolicyName);

    /// <summary>Builds the replica on the given Redis server and key prefix, with an allowance of two requests a minute per client.</summary>
    /// <param name="connectionString">The connection string of the Redis server.</param>
    /// <param name="keyPrefix">The key prefix of the store.</param>
    public RedisPolicyReplica(string connectionString, string keyPrefix)
    {
        _host = new RedisStoreHost(connectionString, keyPrefix, static builder =>
        {
            builder.Services.AddRateLimiter(options => options
                .AddSharedRemoteIpFixedWindowPolicy(PolicyName, permitLimit: 2, window: TimeSpan.FromMinutes(1))
                .UseNoStoreRetryAfterRejection());

            // WHY: The tests set the client address on each request themselves; outside Development the host must say so to start.
            builder.Services.Configure<ClientAddressTrustOptions>(static options => options.DirectClientConnections = true);
        });
        var app = new ApplicationBuilder(_host.Services);
        app.UseRateLimiter();
        app.Run(static _ => Task.CompletedTask);
        _pipeline = app.Build();
    }

    /// <summary>Gets the outages of the shared store that the replica logged, each as one <c>SharedStoreUnavailable</c> event.</summary>
    public IReadOnlyList<RecordedLog> Outages =>
        [.. _host.Logs.Where(static log => log.EventId.Id == RateLimitingTelemetry.SharedStoreUnavailableEventId)];

    /// <summary>Starts the replica's host, as an application does before it serves requests.</summary>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>A task that completes when the host started.</returns>
    public async Task Start(CancellationToken ct) => await _host.Start(ct);

    /// <summary>Sends a request from the given client address to the rate-limited endpoint.</summary>
    /// <param name="clientAddress">The client address.</param>
    /// <returns>The response.</returns>
    public async Task<HttpResponse> Send(string clientAddress)
    {
        var context = new DefaultHttpContext { RequestServices = _host.Services };
        context.Connection.RemoteIpAddress = IPAddress.Parse(clientAddress);
        context.SetEndpoint(_endpoint);
        await _pipeline(context);
        return context.Response;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _host.DisposeAsync();
}
