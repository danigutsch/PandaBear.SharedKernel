using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A loopback HTTP server that redirects <c>/start</c> to <c>/home</c>, answers everything else with 200, and records each request it receives.</summary>
internal sealed class RecordingHttpServer : IDisposable
{
    private readonly HttpListener listener;
    private readonly Task serving;
    private readonly List<string> seen = [];

    /// <summary>Starts the server on a free loopback port.</summary>
    internal RecordingHttpServer()
    {
        (listener, Port) = LoopbackHttpListener.Start();
        listener.Prefixes.Add($"http://localhost:{Port}/");
        serving = Serve();
    }

    /// <summary>Gets the port.</summary>
    internal int Port { get; }

    /// <summary>Stops the server and returns what it received, as <c>METHOD path cookies=N</c>.</summary>
    internal async Task<IReadOnlyList<string>> Stop()
    {
        listener.Close();
        await serving;
        return seen;
    }

    private async Task Serve()
    {
        while (listener.IsListening)
        {
            try
            {
                var context = await listener.GetContextAsync();
                var start = context.Request.Url!.AbsolutePath == "/start";
                seen.Add($"{context.Request.HttpMethod} {context.Request.Url.PathAndQuery} cookies={context.Request.Cookies.Count}");
                context.Response.StatusCode = start ? 302 : 200;
                context.Response.RedirectLocation = start ? "/home" : null;
                context.Response.Close();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException or ArgumentException { ParamName: "handle" })
            {
                return;
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose() => listener.Close();
}
