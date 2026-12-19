using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A metrics store that really listens on a loopback port and answers every query with an empty instant result.</summary>
internal sealed class LoopbackMetricsStore : IDisposable
{
    private readonly HttpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly Task serving;

    /// <summary>Starts listening.</summary>
    internal LoopbackMetricsStore()
    {
        (listener, Port) = LoopbackHttpListener.Start();
        serving = Serve();
    }

    /// <summary>Gets the port.</summary>
    internal int Port { get; }

    private async Task Serve()
    {
        var body = Encoding.UTF8.GetBytes("""{"status":"success","data":{"resultType":"vector","result":[]}}""");
        try
        {
            while (true)
            {
                var context = await listener.GetContextAsync().WaitAsync(stop.Token);
                await context.Response.OutputStream.WriteAsync(body, stop.Token);
                context.Response.Close();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpListenerException or ObjectDisposedException or ArgumentException { ParamName: "handle" })
        {
            // The store was stopped.
        }
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        stop.Cancel();
        serving.GetAwaiter().GetResult();
        listener.Close();
        stop.Dispose();
    }
}
