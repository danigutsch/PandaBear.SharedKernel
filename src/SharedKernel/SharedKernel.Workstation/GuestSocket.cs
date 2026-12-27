using System.Net.Sockets;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Binds a socket to one network device, and tells the failures of a connection that can pass later from those that cannot.</summary>
internal static class GuestSocket
{
    /// <summary>Keeps a socket on a network device, whatever the routes say.</summary>
    /// <exception cref="InvalidOperationException">The host does not allow it, or has no such device.</exception>
    public static void Bind(Socket socket, string device)
    {
        const int SocketLevel = 1;
        const int BindToDevice = 25;
        try
        {
            // WHY: The BindInterface setting of OpenSSH chooses only the source address, and a route could still lead elsewhere.
            socket.SetRawSocketOption(SocketLevel, BindToDevice, Encoding.ASCII.GetBytes(device));
        }
        catch (SocketException exception)
        {
            throw new InvalidOperationException(
                $"Cannot bind a connection to the device {device}: {exception.Message}. An account without rights needs Linux 5.7 or later for it.", exception);
        }
    }

    /// <summary>Returns how a failed connection is reported: an <see cref="IOException"/> only when the guest can answer a later one.</summary>
    /// <param name="target">The address and the device, for the message.</param>
    /// <param name="exception">The failure.</param>
    public static Exception Failure(string target, Exception exception)
    {
        var cause = exception is SocketException ? exception.Message : "it did not answer in time";
        var message = $"Cannot reach {target}: {cause}";
        return exception is SocketException { SocketErrorCode: not (SocketError.TimedOut or SocketError.ConnectionRefused or SocketError.HostUnreachable) }
            ? new InvalidOperationException(message, exception)
            : new IOException(message, exception);
    }
}
