using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Creates the transport of a heartbeat: direct, never following a redirect, never using a proxy and optionally bound to one address.</summary>
internal static class HeartbeatTransport
{
    /// <summary>Creates the handler.</summary>
    /// <param name="address">The address to connect to whatever the origin's host resolves to, or <see langword="null"/>; the TLS name stays the origin's host.</param>
    public static HttpMessageHandler Open(IPAddress? address)
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(10) };
        if (address is not null)
        {
            handler.ConnectCallback = async (context, ct) => await Connect(address, context.DnsEndPoint.Port, ct).ConfigureAwait(false);
        }

        return handler;
    }

    /// <summary>Connects to <paramref name="address"/> and <paramref name="port"/>, skipping name resolution.</summary>
    /// <param name="address">The address to connect to.</param>
    /// <param name="port">The port the request names.</param>
    /// <param name="ct">Cancels the connection.</param>
    public static async ValueTask<Stream> Connect(IPAddress address, int port, CancellationToken ct)
    {
        Socket? socket = null;
        try
        {
            socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(new IPEndPoint(address, port), ct).ConfigureAwait(false);
            var stream = new NetworkStream(socket, ownsSocket: true);
            socket = null;
            return stream;
        }
        finally
        {
            socket?.Dispose();
        }
    }
}
