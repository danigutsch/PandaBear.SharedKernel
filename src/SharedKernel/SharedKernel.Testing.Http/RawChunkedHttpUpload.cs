// Adapted from ViajantesTurismo under its MIT license. See LICENSE.ViajantesTurismo.txt.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SharedKernel.Testing.Http;

/// <summary>
/// Raw HTTP/1.1 client that sends a body with chunked transfer coding, one test-controlled step at a time, and reads
/// the response even when the server answers and closes the connection before the body ends.
/// </summary>
/// <remarks>
/// <see cref="HttpClient"/> sends the whole request body before it reads the response, so a server that rejects the
/// body and closes the connection makes the client fail with a broken pipe instead of returning the response.
/// </remarks>
public sealed class RawChunkedHttpUpload : IDisposable
{
    private static readonly byte[] LastChunk = "0\r\n\r\n"u8.ToArray();
    private readonly TcpClient connection = new();
    private NetworkStream? stream;

    private NetworkStream Connected => stream ?? throw new InvalidOperationException("Start the upload first.");

    /// <summary>Connects and sends the request headers, declaring a chunked body instead of its length.</summary>
    /// <exception cref="ArgumentException">The address is not an absolute HTTP loopback address, or a header value contains a line break.</exception>
    public async Task Start(
        Uri baseUri,
        HttpMethod method,
        string path,
        string authorization,
        string contentType,
        string? ifMatch,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(method);
        var uri = new Uri(baseUri, path);
        if (!uri.IsLoopback || !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
        {
            throw new ArgumentException("The upload requires an HTTP loopback address.", nameof(baseUri));
        }

        var headers = new StringBuilder();
        headers.Append(CultureInfo.InvariantCulture, $"{method} {uri.PathAndQuery} HTTP/1.1\r\n");
        AppendHeader(headers, "Host", uri.Authority);
        AppendHeader(headers, "Transfer-Encoding", "chunked");
        AppendHeader(headers, "Authorization", authorization);
        AppendHeader(headers, "Content-Type", contentType);
        if (ifMatch is not null)
        {
            AppendHeader(headers, "If-Match", ifMatch);
        }

        headers.Append("\r\n");
        var address = uri.HostNameType == UriHostNameType.Dns ? IPAddress.Loopback : IPAddress.Parse(uri.IdnHost);
        await connection.ConnectAsync(address, uri.Port, ct).ConfigureAwait(false);

        // WORKAROUND: Kept for the whole exchange: after a failed write the client reports the socket as not connected and
        // refuses to hand out a new stream, but the answer the server sent first can still be read.
        stream = connection.GetStream();
        await Write(Encoding.ASCII.GetBytes(headers.ToString()), ct).ConfigureAwait(false);
    }

    /// <summary>Sends <paramref name="data"/> as one chunk, framing included, in a single write.</summary>
    /// <exception cref="ArgumentException">The data is empty; an empty chunk would end the body.</exception>
    public async Task SendChunk(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (data.IsEmpty)
        {
            throw new ArgumentException("A chunk needs at least one byte; an empty chunk ends the body.", nameof(data));
        }

        var prefix = Encoding.ASCII.GetBytes(data.Length.ToString("X", CultureInfo.InvariantCulture) + "\r\n");
        var frame = new byte[prefix.Length + data.Length + 2];
        prefix.CopyTo(frame, 0);
        data.CopyTo(frame.AsMemory(prefix.Length));
        frame[^2] = (byte)'\r';
        frame[^1] = (byte)'\n';
        await Write(frame, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends <paramref name="data"/> in chunks of at most <paramref name="chunkSize"/> bytes, then the last chunk. Stops
    /// without an error when the server has already closed the connection, as it does after answering a rejected body;
    /// <see cref="ReadStatusLine"/> then returns that answer.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="chunkSize" /> is less than 1.</exception>
    public async Task SendRemainingChunks(ReadOnlyMemory<byte> data, int chunkSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkSize, 1);

        try
        {
            for (var offset = 0; offset < data.Length; offset += chunkSize)
            {
                await SendChunk(data.Slice(offset, Math.Min(chunkSize, data.Length - offset)), ct).ConfigureAwait(false);
            }

            await Write(LastChunk, ct).ConfigureAwait(false);
        }
        catch (IOException exception) when (IsClosedByPeer(exception))
        {
            // The server closed the connection after it answered; the caller reads the answer from the connection.
        }
    }

    /// <summary>Reads the response status line the server sent on this connection.</summary>
    /// <returns>The status line, or an empty string when the server closed the connection without an answer.</returns>
    public async Task<string> ReadStatusLine(CancellationToken ct)
    {
        using var reader = new StreamReader(Connected, Encoding.ASCII, leaveOpen: true);
        return await reader.ReadLineAsync(ct).ConfigureAwait(false) ?? string.Empty;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        stream?.Dispose();
        connection.Dispose();
    }

    private static bool IsClosedByPeer(IOException exception) =>
        exception.InnerException is SocketException socket
        && socket.SocketErrorCode is SocketError.Shutdown or SocketError.ConnectionReset or SocketError.ConnectionAborted;

    private static void AppendHeader(StringBuilder headers, string name, string value)
    {
        if (value.AsSpan().IndexOfAny('\r', '\n') >= 0)
        {
            throw new ArgumentException($"The {name} header contains a line break.", nameof(value));
        }

        headers.Append(name).Append(": ").Append(value).Append("\r\n");
    }

    private async Task Write(ReadOnlyMemory<byte> bytes, CancellationToken ct)
    {
        await Connected.WriteAsync(bytes, ct).ConfigureAwait(false);
        await Connected.FlushAsync(ct).ConfigureAwait(false);
    }
}
