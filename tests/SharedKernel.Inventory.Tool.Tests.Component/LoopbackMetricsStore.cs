using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A metrics store that really listens on a loopback port and answers every query with an empty instant result.</summary>
internal sealed class LoopbackMetricsStore : IDisposable
{
    private readonly LoopbackServer server;

    /// <summary>Starts listening.</summary>
    public LoopbackMetricsStore()
    {
        var body = Encoding.UTF8.GetBytes("""{"status":"success","data":{"resultType":"vector","result":[]}}""");
        server = LoopbackServer.Start(async context => await context.Response.Body.WriteAsync(body, context.RequestAborted).AsTask());
    }

    /// <summary>Gets the port.</summary>
    public int Port => server.Port;

    /// <summary>Stops listening.</summary>
    public void Dispose() => server.Dispose();
}
