using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Testing.Tests;

/// <summary>Binds a loopback port that a test was given, to see whether it is usable.</summary>
internal static class PortBinding
{
    /// <summary>Returns whether a listener can take the port now.</summary>
    /// <param name="port">The port on the IPv4 loopback address.</param>
    /// <returns><see langword="false"/> when something else listens on it.</returns>
    public static bool Works(int port)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port == port;
        }
        catch (SocketException taken) when (taken.SocketErrorCode is SocketError.AddressAlreadyInUse)
        {
            // WHY: A port is free only when it is found. Test projects run side by side, so another process can take it before this one binds it.
            return false;
        }
    }
}
