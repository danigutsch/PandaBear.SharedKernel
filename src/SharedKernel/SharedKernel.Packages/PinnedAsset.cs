using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>Downloads a release asset with a time limit.</summary>
internal static class PinnedAsset
{
    /// <summary>The most bytes of a release asset as it is published.</summary>
    public const int MaxBytes = 256 * 1024 * 1024;

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    /// <summary>Returns the content of <paramref name="url"/> after it passed its SHA-256.</summary>
    /// <exception cref="HttpRequestException">The download fails.</exception>
    /// <exception cref="InvalidDataException">The content is over the limit or differs from its pin.</exception>
    /// <exception cref="TimeoutException">The download does not finish in time.</exception>
    public static async Task<byte[]> Download(HttpClient client, Uri url, string sha256, int maxBytes, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Timeout);
        try
        {
            return await PinnedDownload.Read(
                client, url, HashAlgorithmName.SHA256, Convert.FromHexString(sha256), maxBytes, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The download did not finish within {Timeout.TotalMinutes:0} minutes.", exception);
        }
    }
}
