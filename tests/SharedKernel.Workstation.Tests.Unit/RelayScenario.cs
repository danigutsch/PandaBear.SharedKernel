using System.Globalization;
using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A far side on the loopback device, and the input and output of a relay to it.</summary>
internal sealed class RelayScenario : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Pipe _input = new();
    private readonly MemoryStream _output = new();

    /// <summary>Starts to listen.</summary>
    public RelayScenario() => _listener.Start();

    /// <summary>Gets what the relay wrote to its output.</summary>
    public byte[] Output => _output.ToArray();

    /// <summary>Gets whether a connection waits at the far side.</summary>
    public bool IsReached => _listener.Pending();

    /// <summary>Returns how a connection to a guest reports a failure.</summary>
    public static Exception Failure(Exception exception) => GuestSocket.Failure("172.30.5.10:22 through sandboxbr0", exception);

    /// <summary>Connects to the far side through a device that has some addresses, and ends the connection.</summary>
    public async Task Open(string device, IReadOnlyList<string> addresses, CancellationToken cancellationToken)
    {
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
        var connection = GuestConnection.Parse(device, "127.0.0.1", port) ?? throw new InvalidOperationException("The target is not valid.");
        using var socket = await connection.Open(_ => addresses, cancellationToken);
    }

    /// <summary>
    /// Relays to the far side over a plain socket, because a host can route the loopback addresses through another device than <c>lo</c>.
    /// </summary>
    public async Task Copy(TimeSpan grace, CancellationToken cancellationToken)
    {
        using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(_listener.LocalEndpoint, cancellationToken);
        await GuestConnection.Copy(_input.Reader.AsStream(), _output, socket, grace, cancellationToken);
    }

    /// <summary>Accepts the connection.</summary>
    public async Task<Socket> Accept(CancellationToken cancellationToken) => await _listener.AcceptSocketAsync(cancellationToken);

    /// <summary>Writes the whole input and ends it.</summary>
    public async Task SendInput(byte[] content, CancellationToken cancellationToken)
    {
        await _input.Writer.WriteAsync(content, cancellationToken);
        await _input.Writer.CompleteAsync();
    }

    /// <summary>Reads what the far side gets until the relay ends that direction.</summary>
    public static async Task<byte[]> ReadToEnd(Socket socket, CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        await using NetworkStream stream = new(socket, ownsSocket: false);
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _input.Writer.Complete();
        _listener.Dispose();
        _output.Dispose();
    }
}
