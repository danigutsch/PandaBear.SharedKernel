// Adapted from ViajantesTurismo under its MIT license. See LICENSE.ViajantesTurismo.txt.

namespace SharedKernel.Testing.Http;

/// <summary>
/// Raw HTTP/1.1 client that declares the full body length, sends only a prefix of it, and then aborts the TCP
/// connection, so the server sees a client that vanished mid-upload.
/// </summary>
public sealed class RawHttpUpload : IDisposable
{
    private readonly LoopbackHttpBodyRequest connection = new();

    /// <summary>Connects, sends the headers and the first <paramref name="bytesToSend"/> body bytes.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="payload" /> or <paramref name="baseUri" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytesToSend" /> is negative or longer than the body.</exception>
    public async Task Send(Uri baseUri, string path, string authorization, MultipartPayload payload, int bytesToSend, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, path)) { Content = new ByteArrayContent([]) };
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Content.Headers.TryAddWithoutValidation("Content-Type", payload.ContentType);
        await Send(request, payload.Body, bytesToSend, ct).ConfigureAwait(false);
    }

    /// <summary>Connects, sends the headers of <paramref name="request"/> and writes a prefix of the raw body.</summary>
    /// <param name="request">The request with an absolute loopback address, its method and headers, such as <c>Authorization</c>, <c>If-Match</c> and the content headers. Its content is not sent: <paramref name="body"/> is.</param>
    /// <param name="body">The whole body, whose length is declared in <c>Content-Length</c>.</param>
    /// <param name="bytesToSend">How many bytes of <paramref name="body"/> to write before the caller waits or aborts.</param>
    /// <param name="ct">Cancellation of the connection and write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytesToSend" /> is negative or longer than the body.</exception>
    /// <exception cref="ArgumentException">The address is not an absolute HTTP loopback address, or a header contains a line break.</exception>
    public async Task Send(HttpRequestMessage request, ReadOnlyMemory<byte> body, int bytesToSend, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(bytesToSend);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bytesToSend, body.Length);

        await connection.Send(request, body[..bytesToSend], body.Length, ct).ConfigureAwait(false);
    }

    /// <summary>Reads the response status line the server sent on this connection.</summary>
    public async Task<string> ReadStatusLine(CancellationToken ct) => await connection.ReadStatusLine(ct).ConfigureAwait(false);

    /// <summary>Aborts the connection with a reset instead of a graceful close.</summary>
    public void Abort() => connection.Abort();

    /// <inheritdoc />
    public void Dispose() => connection.Dispose();
}
