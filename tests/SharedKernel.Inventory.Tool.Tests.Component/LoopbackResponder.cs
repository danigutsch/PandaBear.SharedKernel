using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Answers exactly one request on a loopback port with a fixed status, and stops cleanly whether or not a request arrives.</summary>
internal sealed class LoopbackResponder : IAsyncDisposable
{
    private readonly HttpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly Task served;

    /// <summary>Starts the listener.</summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="location">The redirect location, or <see langword="null"/>.</param>
    internal LoopbackResponder(int status, string? location = null)
    {
        (listener, Port) = LoopbackHttpListener.Start();
        served = Serve(status, location);
    }

    /// <summary>Gets the loopback port.</summary>
    internal int Port { get; }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        listener.Close();
        await served;
        stop.Dispose();
    }

    private async Task Serve(int status, string? location)
    {
        try
        {
            var context = await listener.GetContextAsync().WaitAsync(stop.Token);
            context.Response.StatusCode = status;
            context.Response.RedirectLocation = location;
            context.Response.Close();
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpListenerException or ObjectDisposedException or ArgumentException { ParamName: "handle" })
        {
            // The test ended before a request arrived.
        }
    }
}
