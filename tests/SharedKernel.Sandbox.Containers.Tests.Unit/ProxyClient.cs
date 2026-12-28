using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Talks to a proxy as a command in the sandbox does, and stands in for the hosts that the proxy reaches.</summary>
internal sealed class ProxyClient : IDisposable
{
    private readonly TcpListener _host = new(IPAddress.Loopback, 0);

    /// <summary>Starts the host that stands in for every allowed one. It greets each connection and repeats what it gets.</summary>
    public ProxyClient()
    {
        _host.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                using var client = await _host.AcceptTcpClientAsync();
                var stream = client.GetStream();
                await stream.WriteAsync("hello "u8.ToArray());
                var buffer = new byte[64];
                var read = await stream.ReadAsync(buffer);
                await stream.WriteAsync(buffer.AsMemory(0, read));
            }
        });
    }

    /// <summary>Gets the addresses that were connected to.</summary>
    public List<IPEndPoint> Connected { get; } = [];

    /// <summary>Gets the names that were resolved.</summary>
    public List<string> Resolved { get; } = [];

    /// <summary>Returns a network in which every name has the given addresses, and every connection leads to the host of this client.</summary>
    public RestoreUpstream Upstream(params string[] addresses) => new(
        (host, _) =>
        {
            Resolved.Add(host);
            return addresses.Length == 0 ? Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound)) : Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());
        },
        async (address, cancellationToken) =>
        {
            Connected.Add(address);
            var client = new TcpClient();
            await client.ConnectAsync((IPEndPoint)_host.LocalEndpoint, cancellationToken);
            return client.GetStream();
        });

    /// <summary>Sends text to a proxy and returns everything that comes back until the proxy closes the connection.</summary>
    public static async Task<string> Send(RestoreProxy proxy, string request, string afterwards = "")
    {
        ArgumentNullException.ThrowIfNull(proxy);
        return await Send(proxy.Port, request, afterwards);
    }

    /// <summary>Sends text to the proxy on a port of the loopback and returns everything that comes back until the proxy closes the connection.</summary>
    public static async Task<string> Send(int port, string request, string afterwards = "")
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port, ct);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request + afterwards), ct);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        return await reader.ReadToEndAsync(ct);
    }

    /// <summary>Returns the request for a tunnel.</summary>
    public static string Connect(string authority) => $"CONNECT {authority} HTTP/1.1\r\nHost: {authority}\r\n\r\n";

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();
}
