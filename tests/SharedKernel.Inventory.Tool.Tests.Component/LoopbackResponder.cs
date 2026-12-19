namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Answers every request on a loopback port with a fixed status.</summary>
internal sealed class LoopbackResponder : IAsyncDisposable
{
    private readonly LoopbackServer server;

    /// <summary>Starts the server.</summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="location">The redirect location, or <see langword="null"/>.</param>
    internal LoopbackResponder(int status, string? location = null) => server = LoopbackServer.Start(context =>
    {
        context.Response.StatusCode = status;
        if (location is not null)
        {
            context.Response.Headers.Location = location;
        }

        return Task.CompletedTask;
    });

    /// <summary>Gets the loopback port.</summary>
    internal int Port => server.Port;

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await server.DisposeAsync();
}
