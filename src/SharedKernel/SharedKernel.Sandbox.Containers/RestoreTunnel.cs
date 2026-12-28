using System.Net.Sockets;
using System.Text;

namespace SharedKernel.Sandbox.Containers;

/// <summary>Reads the head of a request to the restore proxy, and carries the bytes of a tunnel.</summary>
internal static class RestoreTunnel
{
    private static readonly TimeSpan HeadTime = TimeSpan.FromSeconds(10);
    private static readonly byte[] HeadEnd = "\r\n\r\n"u8.ToArray();

    /// <summary>Returns the first line of the request and the bytes that came after its head, or no line when the head is too long, too slow or cut off.</summary>
    public static async Task<(string? Line, ReadOnlyMemory<byte> Early)> ReadHead(NetworkStream stream, CancellationToken stop)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(stop);
        time.CancelAfter(HeadTime);
        var head = new byte[RestoreProxy.MostHead];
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

    /// <summary>Copies both directions until one side ends. A client of HTTPS does not close its side before it has the whole answer.</summary>
    public static async Task Relay(Stream client, Stream upstream, CancellationToken stop)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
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
