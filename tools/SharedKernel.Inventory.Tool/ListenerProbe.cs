using System.Globalization;
using System.Net.Sockets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Opens one TCP connection to a port and closes it without sending anything.</summary>
internal static class ListenerProbe
{
    /// <summary>Connects to <paramref name="address"/> and <paramref name="port"/> and classifies the outcome.</summary>
    /// <param name="address">The host.</param>
    /// <param name="port">The port.</param>
    /// <param name="deadline">How long the connection may take.</param>
    /// <param name="ct">Cancels the probe.</param>
    internal static async Task<ListenerState> Connect(string address, int port, TimeSpan deadline, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(address, port, limit.Token).ConfigureAwait(false);
            return ListenerState.Open;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ListenerState.Timeout;
        }
        catch (SocketException ex)
        {
            return ex.SocketErrorCode == SocketError.ConnectionRefused ? ListenerState.Refused : ListenerState.Error;
        }
    }

    /// <summary>Gets how a state is printed.</summary>
    internal static string Describe(ListenerState state) => state switch
    {
        ListenerState.Open => "open",
        ListenerState.Refused => "closed (refused)",
        ListenerState.Timeout => "no answer (filtered or dropped)",
        _ => "unproven (the network failed)"
    };

    /// <summary>Formats a port for a line of output.</summary>
    internal static string Label(string address, int port) => $"{address}:{port.ToString(CultureInfo.InvariantCulture)}";
}
