using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A TLS server on a loopback port that the listener itself owns: it is never closed and re-bound, so a parallel test cannot take its port.</summary>
internal sealed class TlsEndpoint : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task accepting;
    private int handshakes;
    private long received;

    /// <summary>Starts serving <paramref name="certificate"/>.</summary>
    internal TlsEndpoint(X509Certificate2 certificate)
    {
        Certificate = certificate;
        listener.Start();
        accepting = Accept();
    }

    /// <summary>Gets the port.</summary>
    internal int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>Gets or sets the certificate that new connections are served, which is how a test repairs a fault.</summary>
    internal X509Certificate2 Certificate { get; set; }

    /// <summary>Gets how many TLS handshakes were completed by the server.</summary>
    internal int Handshakes => Volatile.Read(ref handshakes);

    /// <summary>Gets how many bytes of application data the clients sent after their handshake.</summary>
    internal long Received => Interlocked.Read(ref received);

    private async Task Accept()
    {
        var sessions = new List<Task>();
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync(stop.Token);
                sessions.Add(Serve(client));
            }
        }
        catch (OperationCanceledException)
        {
            await Task.WhenAll(sessions);
        }
    }

    private async Task Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var tls = new SslStream(client.GetStream());
                await tls.AuthenticateAsServerAsync(Certificate, false, false);
                Interlocked.Increment(ref handshakes);
                var buffer = new byte[256];
                int read;
                while ((read = await tls.ReadAsync(buffer, stop.Token)) > 0)
                {
                    Interlocked.Add(ref received, read);
                }
            }
            catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException or OperationCanceledException or SocketException or ObjectDisposedException)
            {
                // A client that rejects the certificate ends its handshake; that is the case under test, not a server fault.
            }
        }
    }

    /// <summary>Stops serving and releases the port.</summary>
    public void Dispose()
    {
        stop.Cancel();
        accepting.GetAwaiter().GetResult();
        listener.Dispose();
        stop.Dispose();
    }
}
