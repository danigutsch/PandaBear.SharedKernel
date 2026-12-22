using System.Net;
using System.Net.Sockets;
using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>
/// A loopback TCP relay in front of the shared Redis test server that a test can hold: while it is held, it accepts connections and
/// passes no bytes on, like a server whose first connection is slow or that stops answering; once released, it passes everything on.
/// </summary>
internal sealed class RedisRelay : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly EndPoint _server;
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private readonly List<TcpClient> _clients = [];
    private readonly List<Task> _relays = [];
    private readonly Task _accepting;
    private TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _accepted;

    /// <summary>Starts the relay on a free loopback port.</summary>
    /// <param name="connectionString">The connection string of the Redis server to relay to.</param>
    /// <param name="held">Whether the relay starts held.</param>
    /// <param name="connectTimeout">The connect timeout of <see cref="ConnectionString"/>, which is the store's budget for its first connection.</param>
    public RedisRelay(string connectionString, bool held, TimeSpan connectTimeout)
    {
        var options = ConfigurationOptions.Parse(connectionString);
        _server = options.EndPoints.ShouldHaveSingleItem("the test server is one Redis instance");
        if (options.Ssl && string.IsNullOrEmpty(options.SslHost))
        {
            // WHY: the certificate names the server, not the relay.
            options.SslHost = _server is DnsEndPoint dns ? dns.Host : ((IPEndPoint)_server).Address.ToString();
        }

        if (!held)
        {
            _released.SetResult();
        }

        _listener.Start();
        options.EndPoints.Clear();
        options.EndPoints.Add(IPAddress.Loopback, ((IPEndPoint)_listener.LocalEndpoint).Port);
        options.ConnectTimeout = (int)connectTimeout.TotalMilliseconds;
        ConnectionString = options.ToString(includePassword: true);
        _accepting = Accept();
    }

    /// <summary>Gets the connection string of the relay; it carries the server's password.</summary>
    public string ConnectionString { get; }

    /// <summary>Gets the number of connections the relay accepted.</summary>
    public int AcceptedConnections => Volatile.Read(ref _accepted);

    /// <summary>Stops passing bytes on until <see cref="Release"/>.</summary>
    public void Hold()
    {
        lock (_gate)
        {
            if (_released.Task.IsCompleted)
            {
                _released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }

    /// <summary>Passes on the bytes that were held and every later one.</summary>
    public void Release()
    {
        lock (_gate)
        {
            _released.TrySetResult();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        Task[] relays;
        lock (_gate)
        {
            foreach (var client in _clients)
            {
                client.Dispose();
            }

            relays = [.. _relays];
        }

        foreach (var task in (Task[])[_accepting, .. relays])
        {
            try
            {
                await task;
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
                // Stopping the relay ends its pending accept, reads and writes.
            }
        }

        _stop.Dispose();
    }

    private async Task Accept()
    {
        while (!_stop.IsCancellationRequested)
        {
            var client = await _listener.AcceptTcpClientAsync(_stop.Token);
            Interlocked.Increment(ref _accepted);
            var server = new TcpClient();
            lock (_gate)
            {
                _clients.Add(client);
                _clients.Add(server);
                _relays.Add(Relay(client, server));
            }
        }
    }

    private async Task Relay(TcpClient client, TcpClient server)
    {
        await server.Client.ConnectAsync(_server, _stop.Token);
        await Task.WhenAll(Pump(client.GetStream(), server.GetStream()), Pump(server.GetStream(), client.GetStream()));
    }

    private async Task Pump(NetworkStream source, NetworkStream destination)
    {
        var buffer = new byte[16 * 1024];
        while (true)
        {
            var read = await source.ReadAsync(buffer, _stop.Token);
            if (read == 0)
            {
                return;
            }

            Task released;
            lock (_gate)
            {
                released = _released.Task;
            }

            await released.WaitAsync(_stop.Token);
            await destination.WriteAsync(buffer.AsMemory(0, read), _stop.Token);
        }
    }
}
