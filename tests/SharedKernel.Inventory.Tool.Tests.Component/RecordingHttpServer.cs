using Microsoft.AspNetCore.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A loopback HTTP server that redirects <c>/start</c> to <c>/home</c>, answers everything else with 200, and records each request it receives.</summary>
internal sealed class RecordingHttpServer : IDisposable
{
    private readonly LoopbackServer server;
    private readonly List<string> seen = [];

    /// <summary>Starts the server on a free loopback port.</summary>
    internal RecordingHttpServer() => server = LoopbackServer.Start(context =>
    {
        var request = context.Request;
        var start = request.Path == "/start";
        seen.Add($"{request.Method} {request.Path.ToUriComponent()}{request.QueryString.Value} cookies={request.Cookies.Count}");
        context.Response.StatusCode = start ? StatusCodes.Status302Found : StatusCodes.Status200OK;
        if (start)
        {
            context.Response.Headers.Location = "/home";
        }

        return Task.CompletedTask;
    });

    /// <summary>Gets the port.</summary>
    internal int Port => server.Port;

    /// <summary>Stops the server and returns what it received, as <c>METHOD path cookies=N</c>.</summary>
    internal async Task<IReadOnlyList<string>> Stop()
    {
        await server.DisposeAsync();
        return seen;
    }

    /// <inheritdoc/>
    public void Dispose() => server.Dispose();
}
