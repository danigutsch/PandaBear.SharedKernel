using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Plain TCP fixtures: a port that is held open, a port that is reserved but refuses, and a port whose queue is full so it never answers.</summary>
internal sealed class EndpointSockets : IDisposable
{
    private readonly List<Socket> held = [];

    /// <summary>Starts a listener on a free loopback port and keeps it as the server, so the port can never be taken by another test.</summary>
    internal int Open()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        socket.Listen(16);
        held.Add(socket);
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    /// <summary>Reserves a loopback port that is bound and never listens, so a connection to it is refused and the port cannot be taken meanwhile.</summary>
    internal int Closed()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        held.Add(socket);
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    /// <summary>Starts a listener with a full accept queue, so the kernel drops new connection attempts and a client gets no answer at all.</summary>
    internal async Task<int> Silent()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        socket.Listen(0);
        held.Add(socket);
        var port = ((IPEndPoint)socket.LocalEndPoint!).Port;
        for (var attempt = 0; attempt < 16; attempt++)
        {
            var filler = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            held.Add(filler);
            using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            try
            {
                await filler.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), limit.Token);
            }
            catch (OperationCanceledException)
            {
                return port;
            }
        }

        throw new InvalidOperationException("The accept queue never filled.");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var socket in held)
        {
            socket.Dispose();
        }
    }
}
