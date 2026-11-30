using System.Security.Cryptography;

namespace SharedKernel.IO;

/// <summary>
/// Downloads a pinned file, such as a release asset, into memory and returns it only after its size and digest were
/// checked, so nothing unverified reaches an installation step. The caller owns the URL, the pin and the retry policy.
/// </summary>
public static class PinnedDownload
{
    /// <summary>Requests <paramref name="uri"/> and returns the response body when it matches the pinned digest.</summary>
    /// <param name="client">The client that sends the request. It stays owned by the caller.</param>
    /// <param name="uri">The absolute address of the file.</param>
    /// <param name="algorithm">The hash algorithm of the pin, such as SHA-256 or SHA-512.</param>
    /// <param name="digest">The pinned digest bytes.</param>
    /// <param name="maxBytes">The largest accepted body.</param>
    /// <param name="ct">Cancels the download.</param>
    /// <returns>The verified bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> or <paramref name="uri"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="HttpRequestException">
    /// The request fails or the response has no success status; the status is in <see cref="HttpRequestException.StatusCode"/>.
    /// </exception>
    /// <exception cref="InvalidDataException">The body is larger than <paramref name="maxBytes"/> or does not match the digest.</exception>
    /// <exception cref="CryptographicException"><paramref name="algorithm"/> is not supported.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<byte[]> Read(
        HttpClient client, Uri uri, HashAlgorithmName algorithm, ReadOnlyMemory<byte> digest, int maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"The download failed with HTTP status {(int)response.StatusCode}.", inner: null, response.StatusCode);
        }

        var content = await BoundedReader.ReadContent(response.Content, maxBytes, ct).ConfigureAwait(false)
            ?? throw new InvalidDataException($"The download is larger than {maxBytes} bytes.");
        return CryptographicOperations.HashData(algorithm, content).AsSpan().SequenceEqual(digest.Span)
            ? content
            : throw new InvalidDataException("The download does not match its pinned digest.");
    }
}
