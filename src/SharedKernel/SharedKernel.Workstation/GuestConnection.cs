using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Workstation;

/// <summary>
/// A TCP connection to a guest that can leave the host only through one network device, whatever the routes say. SSH uses it as its proxy
/// command, so that nothing meant for the guest can go anywhere else.
/// </summary>
public sealed class GuestConnection
{
    // WHY: The end of the input closes only one direction, so an answer that is on its way still arrives.
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(20);

    private readonly string _device;
    private readonly IPAddress _address;
    private readonly ushort _port;

    private GuestConnection(string device, IPAddress address, ushort port)
    {
        _device = device;
        _address = address;
        _port = port;
    }

    /// <summary>Reads the target of a connection.</summary>
    /// <param name="device">The network device that the connection is bound to.</param>
    /// <param name="address">A canonical IPv4 address. A name is not accepted, because a name server would decide where it leads.</param>
    /// <param name="port">The port.</param>
    /// <returns>The connection, which is not open yet, or <see langword="null"/> when a part has another form.</returns>
    public static GuestConnection? Parse(string? device, string? address, string? port) =>
        IsDevice(device)
        && Ipv4Range.TryParse(address, out _)
        && IPAddress.TryParse(address, out var target)
        && port is not ['0', ..]
        && ushort.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? new GuestConnection(device!, target, number)
            : null;

    /// <summary>Connects, and copies the input to the guest and what the guest sends to the output until one side ends.</summary>
    /// <param name="input">What the guest gets. A read of it that still waits at the end is left behind.</param>
    /// <param name="output">Receives what the guest sends.</param>
    /// <param name="cancellationToken">Cancels the connection attempt and the relay.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The guest does not answer through the device. A later attempt may pass.</exception>
    /// <exception cref="InvalidOperationException">
    /// The device does not have exactly one IPv4 network, the address is not in it, or the host does not allow the connection.
    /// </exception>
    /// <exception cref="PlatformNotSupportedException">The host does not run Linux.</exception>
    public async Task Relay(Stream input, Stream output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        using var socket = await Open(GuestInterfaces.Addresses, cancellationToken).ConfigureAwait(false);
        await Copy(input, output, socket, Grace, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Connects a socket that the kernel keeps on the device.</summary>
    /// <param name="addresses">Returns the IPv4 addresses of a device with their prefixes.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <exception cref="IOException">The guest does not answer through the device. A later attempt may pass.</exception>
    /// <exception cref="InvalidOperationException">The address is not in the one network of the device, or the host does not allow the connection.</exception>
    /// <exception cref="PlatformNotSupportedException">The host does not run Linux.</exception>
    internal async Task<Socket> Open(Func<string, IReadOnlyList<string>> addresses, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("A connection that is bound to a device needs Linux.");
        }

        if (addresses(_device) is not [var only] || !Ipv4Range.Parse(only).Overlaps(Ipv4Range.Parse(_address.ToString())))
        {
            throw new InvalidOperationException($"The address {_address} is not in the one IPv4 network that the device {_device} must have.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ConnectLimit);
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            GuestSocket.Bind(socket, _device);
            await socket.ConnectAsync(_address, _port, limit.Token).ConfigureAwait(false);
            return socket;
        }
        catch (Exception exception)
        {
            socket.Dispose();
            if (exception is SocketException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw GuestSocket.Failure(string.Create(CultureInfo.InvariantCulture, $"{_address}:{_port} through {_device}"), exception);
            }

            throw;
        }
    }

    /// <summary>Copies both directions over a connected socket until the far side ends, or for a grace period after the input ended.</summary>
    /// <param name="input">What the far side gets.</param>
    /// <param name="output">Receives what the far side sends.</param>
    /// <param name="socket">The socket.</param>
    /// <param name="grace">How long to wait for the far side after the input ended.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    internal static async Task Copy(Stream input, Stream output, Socket socket, TimeSpan grace, CancellationToken cancellationToken)
    {
        NetworkStream stream = new(socket, ownsSocket: false);
        await using (stream.ConfigureAwait(false))
        {
            // WHY: A read of a console or a pipe cannot be canceled, so a thread that does not keep the process alive does it.
            TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
            new Thread(() => Send(input, stream, socket, sent)) { IsBackground = true }.Start();
            var received = stream.CopyToAsync(output, cancellationToken);
            await Task.WhenAny(received, sent.Task).ConfigureAwait(false);
            try
            {
                await received.WaitAsync(grace, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // WHY: The input has ended and the far side sends nothing more, so nobody waits for the rest.
            }

            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsDevice(string? device) =>
        device is { Length: > 0 and <= GuestForm.MaxInterface } && char.IsAsciiLetterOrDigit(device[0]) && DeclarationRules.IsName(device, "._-");

    private static void Send(Stream input, NetworkStream stream, Socket socket, TaskCompletionSource sent)
    {
        try
        {
            input.CopyTo(stream);
            socket.Shutdown(SocketShutdown.Send);
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            // WHY: The far side or the caller has ended the connection, and the other direction reports how.
        }

        sent.TrySetResult();
    }
}
