using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Testing.AspNetCore;

namespace SharedKernel.Testing.Tests;

/// <summary>A loopback Kestrel server with an upload endpoint that reads the body to its end, observed by a request probe.</summary>
internal sealed class UploadWireHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private long _received;
    private readonly TaskCompletionSource _readFailed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private UploadWireHost(WebApplication app, RequestLifetimeProbe probe, Uri baseAddress)
    {
        _app = app;
        Probe = probe;
        BaseAddress = baseAddress;
    }

    /// <summary>Gets the probe that observes the upload route.</summary>
    public RequestLifetimeProbe Probe { get; }

    /// <summary>Gets the loopback address of the server.</summary>
    public Uri BaseAddress { get; }

    /// <summary>Gets the number of body bytes the endpoint read.</summary>
    public long Received => Volatile.Read(ref _received);

    /// <summary>Gets a task that completes when the endpoint's body read failed, as it does when the client vanishes.</summary>
    public Task ReadFailed => _readFailed.Task;

    /// <summary>Starts the server on a free loopback port.</summary>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>The running server.</returns>
    public static async Task<UploadWireHost> Start(CancellationToken ct)
    {
        var probe = new RequestLifetimeProbe("/upload");
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        RequestProbeStartupFilter.Register(builder.Services, probe);
        var app = builder.Build();
        UploadWireHost? host = null;
        app.MapMethods("/upload", ["POST", "PUT"], async (HttpContext context) =>
        {
            var buffer = new byte[4096];
            try
            {
                int read;
                while ((read = await context.Request.Body.ReadAsync(buffer, context.RequestAborted)) > 0)
                {
                    _ = Interlocked.Add(ref host!._received, read);
                }
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException or BadHttpRequestException)
            {
                host!._readFailed.TrySetResult();
                await HoldUntilAborted(context.RequestAborted);
                return Microsoft.AspNetCore.Http.Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
            }

            return Microsoft.AspNetCore.Http.Results.Ok(host!.Received);
        });
        await app.StartAsync(ct);
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        host = new UploadWireHost(app, probe, new Uri(address));
        return host;
    }

    /// <summary>Waits until the request token fired and the body read failed, and says what the probe saw when it did not.</summary>
    /// <param name="ct">Cancels the wait.</param>
    /// <exception cref="InvalidOperationException">The server did not observe the vanished client within 30 seconds.</exception>
    public async Task WaitForAbort(CancellationToken ct)
    {
        try
        {
            await Task.WhenAll(Probe.Aborted, ReadFailed).WaitAsync(TimeSpan.FromSeconds(30), ct);
        }
        catch (TimeoutException timeout)
        {
            throw new InvalidOperationException(
                $"The server did not observe the vanished client: token fired={Probe.Aborted.IsCompleted}, "
                + $"body read failed={ReadFailed.IsCompleted}, request finished={Probe.Finished.IsCompleted}, "
                + $"status={Probe.StatusCode}, body bytes read={Probe.BytesRead}.",
                timeout);
        }
    }

    /// <summary>
    /// Keeps the request in flight until Kestrel cancels its token. The body read can fail before Kestrel signals the
    /// abort, and a request that has already finished never sees the token fire, so a handler that returned at once
    /// would make the abort a race that the Windows loopback reset loses.
    /// </summary>
    private static async Task HoldUntilAborted(CancellationToken requestAborted)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), requestAborted);
        }
        catch (OperationCanceledException) when (requestAborted.IsCancellationRequested)
        {
            // The abort the test waits for was signaled.
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
