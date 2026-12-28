using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SharedKernel.Sandbox.Containers;

/// <summary>
/// A proxy on the loopback of this machine for one restore command. It only opens tunnels (<c>CONNECT</c>) to port 443 of the hosts on its list,
/// and only to public addresses. Everything else is refused and kept as a <see cref="SandboxDenial"/>.
/// </summary>
internal sealed class RestoreProxy : IAsyncDisposable
{
    /// <summary>The only port that a tunnel may lead to.</summary>
    public const int Port443 = 443;

    /// <summary>How many different refusals are kept.</summary>
    public const int MostDenials = 100;

    /// <summary>How long the text of a refused target may be.</summary>
    public const int MostTarget = 200;

    /// <summary>How long the head of a request may be.</summary>
    public const int MostHead = 8 * 1024;

    private const string Established = "HTTP/1.1 200 Connection established\r\n\r\n";
    private const string Forbidden = "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
    private const string BadGateway = "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
    private static readonly TimeSpan HeadTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectTime = TimeSpan.FromSeconds(30);
    private static readonly byte[] HeadEnd = "\r\n\r\n"u8.ToArray();

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly HashSet<string> _hosts;
    private readonly RestoreUpstream _upstream;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<SandboxDenial> _denials = [];
    private readonly HashSet<Task> _connections = [];
    private readonly Lock _lock = new();
    private readonly Task _accepting;

    private RestoreProxy(IEnumerable<string> hosts, RestoreUpstream upstream)
    {
        _hosts = new HashSet<string>(hosts.Select(Normalize), StringComparer.Ordinal);
        _upstream = upstream;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = Task.Run(Accept);
    }

    /// <summary>Gets the port on the loopback of this machine.</summary>
    public int Port { get; }

    /// <summary>Gets what was refused so far, each target and reason once.</summary>
    public IReadOnlyList<SandboxDenial> Denials
    {
        get
        {
            lock (_lock)
            {
                return [.. _denials];
            }
        }
    }

    /// <summary>Starts a proxy for a list of hosts.</summary>
    public static RestoreProxy Start(IEnumerable<string> hosts, RestoreUpstream upstream) => new(hosts, upstream);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        await _accepting.ConfigureAwait(false);
        Task[] open;
        lock (_lock)
        {
            open = [.. _connections];
        }

        await Task.WhenAll(open).ConfigureAwait(false);
        _listener.Dispose();
        _stop.Dispose();
    }

    private static string Normalize(string host) => host.TrimEnd('.').ToLowerInvariant();

    private static string Describe(string text)
    {
        var plain = new string([.. text.Select(static character => character is >= ' ' and <= '~' ? character : '?')]);
        return plain.Length > MostTarget ? plain[..MostTarget] : plain;
    }

    private async Task Accept()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            var connection = Serve(client);
            lock (_lock)
            {
                _connections.Add(connection);
            }

            _ = connection.ContinueWith(
                finished =>
                {
                    lock (_lock)
                    {
                        _connections.Remove(finished);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }

    private async Task Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var (line, early) = await ReadHead(stream).ConfigureAwait(false);
                if (line is null)
                {
                    return;
                }

                if (Refusal(line, out var host) is { } reason)
                {
                    await Refuse(stream, line, reason).ConfigureAwait(false);
                    return;
                }

                var upstream = await Open(stream, line, host).ConfigureAwait(false);
                if (upstream is null)
                {
                    return;
                }

                await using (upstream.ConfigureAwait(false))
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(Established), _stop.Token).ConfigureAwait(false);
                    await upstream.WriteAsync(early, _stop.Token).ConfigureAwait(false);
                    await Relay(stream, upstream).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // WHY: A connection that breaks, or that the end of the command cuts, has nothing to report: the command sees the failure itself.
            }
        }
    }

    // Returns the first line of the request and the bytes that came after its head, or no line when the head is too long, too slow or cut off.
    private async Task<(string? Line, ReadOnlyMemory<byte> Early)> ReadHead(NetworkStream stream)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        time.CancelAfter(HeadTime);
        var head = new byte[MostHead];
        var length = 0;
        while (length < head.Length)
        {
            var read = await stream.ReadAsync(head.AsMemory(length), time.Token).ConfigureAwait(false);
            if (read == 0)
            {
                return (null, default);
            }

            length += read;
            var end = head.AsSpan(0, length).IndexOf(HeadEnd);
            if (end >= 0)
            {
                var firstLine = head.AsSpan(0, end).IndexOf("\r\n"u8);
                var line = Encoding.ASCII.GetString(head, 0, firstLine < 0 ? end : firstLine);
                return (line, head.AsMemory(end + HeadEnd.Length, length - end - HeadEnd.Length));
            }
        }

        return (null, default);
    }

    // Returns why a request is refused, or the host that it may reach.
    private string? Refusal(string line, out string host)
    {
        host = string.Empty;
        var parts = line.Split(' ');
        if (parts is not ["CONNECT", var authority, _])
        {
            return "Only tunnels (CONNECT) are allowed.";
        }

        var colon = authority.LastIndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || authority[(colon + 1)..] != "443")
        {
            return "Only port 443 is allowed.";
        }

        host = Normalize(authority[..colon]);
        return _hosts.Contains(host) ? null : "The host is not on the list.";
    }

    // Returns the connection to the host, or nothing after it answered the command why there is none.
    private async Task<Stream?> Open(NetworkStream stream, string line, string host)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        time.CancelAfter(ConnectTime);
        IPAddress[] addresses;
        try
        {
            addresses = await _upstream.Resolve(host, time.Token).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            addresses = [];
        }

        // WHY: The tunnel goes to the address that was checked, so a name cannot change to a private address between the check and the connection.
        IPAddress[] allowed = [.. addresses.Where(PublicAddress.Is)];
        if (addresses.Length > 0 && allowed.Length == 0)
        {
            await Refuse(stream, line, "The host has only addresses of private networks or of this machine.").ConfigureAwait(false);
            return null;
        }

        foreach (var address in allowed)
        {
            try
            {
                return await _upstream.Connect(new IPEndPoint(address, Port443), time.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is SocketException or IOException)
            {
                // WHY: The next address of the host may answer.
            }
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(BadGateway), _stop.Token).ConfigureAwait(false);
        return null;
    }

    private async Task Refuse(NetworkStream stream, string line, string reason)
    {
        var parts = line.Split(' ');
        var denial = new SandboxDenial(Describe(parts is ["CONNECT", var authority, _] ? authority : line), reason);
        lock (_lock)
        {
            if (_denials.Count < MostDenials && !_denials.Contains(denial))
            {
                _denials.Add(denial);
            }
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(Forbidden), _stop.Token).ConfigureAwait(false);
    }

    // WHY: The tunnel ends when one side ends. A client of HTTPS does not close its side before it has the whole answer.
    private async Task Relay(Stream client, Stream upstream)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        Task[] copies = [client.CopyToAsync(upstream, end.Token), upstream.CopyToAsync(client, end.Token)];
        await Task.WhenAny(copies).ConfigureAwait(false);
        await end.CancelAsync().ConfigureAwait(false);
        try
        {
            await Task.WhenAll(copies).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // WHY: Stopping the other direction is how the tunnel ends.
        }
    }
}
