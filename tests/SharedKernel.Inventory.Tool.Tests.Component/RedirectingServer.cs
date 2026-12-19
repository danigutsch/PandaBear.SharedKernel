using Microsoft.AspNetCore.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A loopback server whose <c>/start</c> answers with a redirect and a cookie, and which records the path and the cookie header of every request.</summary>
internal sealed class RedirectingServer : IDisposable
{
    private readonly LoopbackServer server;

    /// <summary>Initializes a new instance of the <see cref="RedirectingServer"/> class and starts serving.</summary>
    internal RedirectingServer() => server = LoopbackServer.Start(context =>
    {
        Paths.Add(context.Request.Path.ToUriComponent());
        Cookies.Add(context.Request.Headers.TryGetValue("Cookie", out var cookie) ? cookie.ToString() : null);
        if (context.Request.Path == "/start")
        {
            context.Response.StatusCode = StatusCodes.Status302Found;
            context.Response.Headers.Location = "/elsewhere";
            context.Response.Headers.SetCookie = "session=issued; Path=/";
        }

        return Task.CompletedTask;
    });

    /// <summary>Gets the origin of the server.</summary>
    internal Uri Origin => server.Origin;

    /// <summary>Gets the path of each request, in order.</summary>
    internal List<string> Paths { get; } = [];

    /// <summary>Gets the cookie header of each request, in order, or <see langword="null"/> where there was none.</summary>
    internal List<string?> Cookies { get; } = [];

    /// <inheritdoc/>
    public void Dispose() => server.Dispose();
}
