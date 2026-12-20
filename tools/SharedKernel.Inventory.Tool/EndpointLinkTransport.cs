using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>Creates the transport of the link checks: direct, never redirected or proxied, validated against the declared authorities, and connected to the declared address of a pinned host without asking DNS.</summary>
internal static class EndpointLinkTransport
{
    /// <summary>Creates the handler.</summary>
    /// <param name="trust">The authorities that a chain is validated against.</param>
    /// <param name="declared">Whether the authorities are a declared bundle rather than the system store.</param>
    /// <param name="pins">The address of each pinned <c>host:port</c>.</param>
    public static HttpMessageHandler Open(EndpointTrust trust, bool declared, IReadOnlyDictionary<string, IPAddress> pins)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            SslOptions = declared
                ? new SslClientAuthenticationOptions { CertificateChainPolicy = trust.Policy(ignoreTime: false) }
                : new SslClientAuthenticationOptions { CertificateRevocationCheckMode = X509RevocationMode.Online }
        };
        if (pins.Count > 0)
        {
            handler.ConnectCallback = async (context, ct) => await Connect(context.DnsEndPoint, pins, ct).ConfigureAwait(false);
        }

        return handler;
    }

    private static async ValueTask<Stream> Connect(DnsEndPoint target, IReadOnlyDictionary<string, IPAddress> pins, CancellationToken ct)
    {
        if (pins.TryGetValue($"{target.Host}:{target.Port}", out var address))
        {
            return await HeartbeatTransport.Connect(address, target.Port, ct).ConfigureAwait(false);
        }

        Socket? socket = null;
        try
        {
            socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(target, ct).ConfigureAwait(false);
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
