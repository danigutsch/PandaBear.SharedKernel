using System.Net;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A Kestrel server on an ephemeral loopback port that answers every request with one handler.</summary>
internal sealed class LoopbackServer : IDisposable, IAsyncDisposable
{
    private readonly WebApplication app;

    private LoopbackServer(WebApplication app, int port)
    {
        this.app = app;
        Port = port;
    }

    /// <summary>Gets the port that the operating system assigned.</summary>
    internal int Port { get; }

    /// <summary>Gets the origin of the server.</summary>
    internal Uri Origin => new($"http://127.0.0.1:{Port}/");

    /// <summary>Starts a server that runs the handler for every request.</summary>
    internal static LoopbackServer Start(RequestDelegate handler)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(static options => options.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.UseWebSockets();
        app.Run(handler);
        app.StartAsync().GetAwaiter().GetResult();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        return new LoopbackServer(app, new Uri(address).Port);
    }

    /// <summary>Starts a server that runs one WebSocket session and reports its outcome through <paramref name="served"/>.</summary>
    internal static LoopbackServer StartSession(Func<WebSocket, Task> session, out Task served)
    {
        var outcome = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        served = outcome.Task;
        return Start(async context =>
        {
            try
            {
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                await session(socket);
                outcome.TrySetResult();
            }
            catch (Exception exception)
            {
                outcome.TrySetException(exception);
                throw;
            }
        });
    }

    /// <summary>Stops the server and aborts any request that is still running.</summary>
    public async ValueTask DisposeAsync()
    {
        await app.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
        await app.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
