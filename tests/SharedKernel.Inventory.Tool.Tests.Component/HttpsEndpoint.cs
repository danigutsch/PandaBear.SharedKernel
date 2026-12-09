using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An HTTPS server on a loopback port that the listener itself owns. It answers every request with one fixed body and records the server name and the request head that each client sent.</summary>
internal sealed class HttpsEndpoint : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task accepting;
    private readonly X509Certificate2 certificate;
    private readonly string body;
    private readonly List<string> names = [];
    private readonly List<string> heads = [];

    /// <summary>Starts serving.</summary>
    /// <param name="certificate">The certificate to present.</param>
    /// <param name="body">The body of every answer.</param>
    internal HttpsEndpoint(X509Certificate2 certificate, string body)
    {
        this.certificate = certificate;
        this.body = body;
        listener.Start();
        accepting = Accept();
    }

    /// <summary>Gets the port.</summary>
    internal int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>Gets the server name that each client sent in its handshake.</summary>
    internal IReadOnlyList<string> ServerNames
    {
        get
        {
            lock (names)
            {
                return [.. names];
            }
        }
    }

    /// <summary>Gets the head of each request that was received.</summary>
    internal IReadOnlyList<string> Requests
    {
        get
        {
            lock (heads)
            {
                return [.. heads];
            }
        }
    }

    private async Task Accept()
    {
        var sessions = new List<Task>();
        try
        {
            while (true)
            {
                sessions.Add(Serve(await listener.AcceptTcpClientAsync(stop.Token)));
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
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificateSelectionCallback = (_, name) =>
                    {
                        lock (names)
                        {
                            names.Add(name ?? string.Empty);
                        }

                        return certificate;
                    }
                }, stop.Token);
                var head = await ReadHead(tls);
                lock (heads)
                {
                    heads.Add(head);
                }

                var payload = Encoding.UTF8.GetBytes(body);
                await tls.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n"), stop.Token);
                await tls.WriteAsync(payload, stop.Token);
                await tls.FlushAsync(stop.Token);
            }
            catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException or OperationCanceledException or SocketException or ObjectDisposedException)
            {
                // A client that rejects the certificate ends its handshake; that is the case under test, not a server fault.
            }
        }
    }

    private async Task<string> ReadHead(SslStream tls)
    {
        var text = new StringBuilder();
        var buffer = new byte[512];
        while (!text.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await tls.ReadAsync(buffer, stop.Token);
            if (read == 0)
            {
                break;
            }

            text.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        return text.ToString();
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
