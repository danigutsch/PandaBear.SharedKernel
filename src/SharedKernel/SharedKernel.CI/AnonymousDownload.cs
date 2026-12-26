using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace SharedKernel.CI;

/// <summary>
/// Reads what an HTTPS address serves to a caller without credentials, so that a publisher can prove that a pinned
/// address serves the bytes it published. It follows redirects only to HTTPS and retries as the other downloads do.
/// </summary>
/// <param name="createHttpHandler">Creates the HTTP handler of one read, which disposes it. It must not follow redirects itself or add credentials.</param>
/// <param name="userAgent">Names the caller in the request.</param>
public sealed class AnonymousDownload(Func<HttpMessageHandler> createHttpHandler, ProductInfoHeaderValue userAgent)
{
    /// <summary>Gets the timeout, the attempts and the retry delay of the download.</summary>
    public CandidateDownloadLimits Limits { get; init; } = CandidateDownloadLimits.Default;

    /// <summary>Gets the clock of the download's timeout and retries, or <see langword="null"/> for the system clock.</summary>
    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Downloads <paramref name="address"/> without credentials and returns the SHA-256 of its body. The body is not kept.</summary>
    /// <param name="address">The absolute HTTPS address.</param>
    /// <param name="maxBytes">The largest accepted body.</param>
    /// <param name="ct">Cancels the download.</param>
    /// <returns>The SHA-256 as 64 lowercase hexadecimal digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="address"/> is not an absolute HTTPS address.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="HttpRequestException">The server refused the request, or a redirect left HTTPS.</exception>
    /// <exception cref="InvalidDataException">The body is larger than <paramref name="maxBytes"/>.</exception>
    /// <exception cref="TimeoutException">An attempt took longer than the request timeout.</exception>
    public async Task<string> Sha256(Uri address, long maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The address must be an absolute HTTPS address.", nameof(address));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        using var client = new HttpClient(createHttpHandler(), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(userAgent);
        using var sha256 = SHA256.Create();
        var hashing = new CryptoStream(Stream.Null, sha256, CryptoStreamMode.Write);
        await using (hashing.ConfigureAwait(false))
        {
            var limit = string.Create(CultureInfo.InvariantCulture, $"the limit of {maxBytes} bytes");
            await new ReleaseAssetClient(client, TimeProvider ?? TimeProvider.System, Limits).Copy(address, hashing, maxBytes, limit, ct).ConfigureAwait(false);
            await hashing.FlushFinalBlockAsync(ct).ConfigureAwait(false);
        }

        return Convert.ToHexStringLower(sha256.Hash!);
    }
}
