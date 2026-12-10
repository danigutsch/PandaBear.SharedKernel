using System.Net.WebSockets;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory WebSocket that delivers scripted text messages and records every message sent.</summary>
internal sealed class ScriptedWebSocket : WebSocket
{
    private readonly Queue<string> incoming;

    /// <summary>Creates a socket that delivers the messages in order and then closes.</summary>
    internal ScriptedWebSocket(params string[] messages) => incoming = new Queue<string>(messages);

    /// <summary>Gets the text of every message sent.</summary>
    internal List<string> Sent { get; } = [];

    /// <inheritdoc />
    public override WebSocketCloseStatus? CloseStatus => null;

    /// <inheritdoc />
    public override string? CloseStatusDescription => null;

    /// <inheritdoc />
    public override WebSocketState State => WebSocketState.Open;

    /// <inheritdoc />
    public override string? SubProtocol => null;

    /// <inheritdoc />
    public override void Abort()
    {
    }

    /// <inheritdoc />
    public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public override void Dispose()
    {
    }

    /// <inheritdoc />
    public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(incoming.Dequeue());
        bytes.CopyTo(buffer.AsSpan());
        return Task.FromResult(new WebSocketReceiveResult(bytes.Length, WebSocketMessageType.Text, true));
    }

    /// <inheritdoc />
    public override ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(incoming.Dequeue());
        bytes.AsSpan().CopyTo(buffer.Span);
        return ValueTask.FromResult(new ValueWebSocketReceiveResult(bytes.Length, WebSocketMessageType.Text, true));
    }

    /// <inheritdoc />
    public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
    {
        Sent.Add(Encoding.UTF8.GetString(buffer));
        return Task.CompletedTask;
    }
}
