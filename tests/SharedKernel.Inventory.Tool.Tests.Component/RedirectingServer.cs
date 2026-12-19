using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A loopback server whose <c>/start</c> answers with a redirect and a cookie, and which records the path and the cookie header of every request.</summary>
internal sealed class RedirectingServer : IDisposable
{
    private readonly HttpListener listener;
    private readonly Task serving;

    /// <summary>Initializes a new instance of the <see cref="RedirectingServer"/> class and starts serving.</summary>
    internal RedirectingServer()
    {
        (listener, var port) = LoopbackHttpListener.Start();
        Origin = new Uri($"http://127.0.0.1:{port}/");
        serving = Task.Run(Serve);
    }

    /// <summary>Gets the origin of the server.</summary>
    internal Uri Origin { get; }

    /// <summary>Gets the path of each request, in order.</summary>
    internal List<string> Paths { get; } = [];

    /// <summary>Gets the cookie header of each request, in order, or <see langword="null"/> where there was none.</summary>
    internal List<string?> Cookies { get; } = [];

    /// <inheritdoc/>
    public void Dispose()
    {
        listener.Stop();
        serving.GetAwaiter().GetResult();
        listener.Close();
    }

    private async Task Serve()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or ArgumentException { ParamName: "handle" })
            {
                return;
            }

            Paths.Add(context.Request.Url!.AbsolutePath);
            Cookies.Add(context.Request.Headers["Cookie"]);
            if (context.Request.Url.AbsolutePath == "/start")
            {
                context.Response.StatusCode = 302;
                context.Response.Headers["Location"] = "/elsewhere";
                context.Response.Headers["Set-Cookie"] = "session=issued; Path=/";
            }

            context.Response.Close();
        }
    }
}
