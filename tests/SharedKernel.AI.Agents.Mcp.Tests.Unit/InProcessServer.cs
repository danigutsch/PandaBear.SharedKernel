using System.IO.Pipelines;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Mcp.Tests.Unit;

/// <summary>A Model Context Protocol server in this process, reached through pipes in place of a child process.</summary>
internal sealed class InProcessServer : IAsyncDisposable
{
    private readonly Pipe _toServer = new();
    private readonly Pipe _toClient = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly McpServer _server;
    private readonly Task _running;

    /// <summary>Starts a server with the given tools.</summary>
    public InProcessServer(params McpServerTool[] tools)
    {
        var options = new McpServerOptions { ServerInfo = new Implementation { Name = "test", Version = "1" }, ToolCollection = [] };
        foreach (var tool in tools)
        {
            options.ToolCollection.Add(tool);
        }

        Tools = options.ToolCollection;
        _server = McpServer.Create(new StreamServerTransport(_toServer.Reader.AsStream(), _toClient.Writer.AsStream()), options);
        _running = _server.RunAsync(_stop.Token);
    }

    /// <summary>Gets the tools, which a test can change while the server runs.</summary>
    public McpServerPrimitiveCollection<McpServerTool> Tools { get; }

    /// <summary>Connects to the server.</summary>
    public async Task<McpConnection> Connect(TimeSpan? timeLimit = null, HostListProxy? proxy = null) => await McpConnection.Open(
        new McpServerSettings("docs") { Command = ["in-process"], TimeLimit = timeLimit ?? TimeSpan.FromSeconds(30) },
        new StreamClientTransport(_toServer.Writer.AsStream(), _toClient.Reader.AsStream()),
        TestContext.Current.CancellationToken,
        proxy);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        try
        {
            await _running;
        }
        catch (OperationCanceledException)
        {
            // The server stops because the test is over.
        }

        await _server.DisposeAsync();
        _stop.Dispose();
    }
}
