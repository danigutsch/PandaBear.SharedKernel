using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Sandbox.Containers;

/// <summary>How the proxy of a restore command reaches the hosts on its list.</summary>
/// <param name="Resolve">Returns the addresses of a host name.</param>
/// <param name="Connect">Opens a connection to an address.</param>
internal sealed record RestoreUpstream(Func<string, CancellationToken, Task<IPAddress[]>> Resolve, Func<IPEndPoint, CancellationToken, Task<Stream>> Connect)
{
    /// <summary>Gets the network of this machine.</summary>
    public static RestoreUpstream Network { get; } = new(
        static async (host, cancellationToken) => await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false),
        static async (address, cancellationToken) =>
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(address, cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        });
}
