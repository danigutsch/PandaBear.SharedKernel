using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Starts framework HTTP listeners on ephemeral loopback ports without losing a port to a concurrent test.</summary>
internal static class LoopbackHttpListener
{
    /// <summary>Starts a listener on a free loopback port, choosing another port when a concurrent bind wins the first.</summary>
    /// <exception cref="HttpListenerException">No free loopback port could be bound after repeated attempts.</exception>
    internal static (HttpListener Listener, int Port) Start()
    {
        for (var attempt = 1; ; attempt++)
        {
            int port;
            using (var probe = new TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                port = ((IPEndPoint)probe.LocalEndpoint).Port;
            }

            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            try
            {
                listener.Start();
                return (listener, port);
            }
            catch (HttpListenerException) when (attempt < 20)
            {
                // The probe released the port before the listener bound it, so a parallel test may have taken it.
                listener.Close();
            }
        }
    }
}
