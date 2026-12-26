using System.Security.Cryptography;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Downloads a release asset with a time limit.</summary>
internal static class PinnedAsset
{
    /// <summary>The most bytes of a release asset as it is published.</summary>
    public const int MaxBytes = 256 * 1024 * 1024;

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    /// <summary>Downloads <paramref name="url"/> with a new client, and returns a failure instead of throwing one of the exceptions of <see cref="Download"/>.</summary>
    public static async Task<Result<byte[]>> Fetch(Func<HttpClient> createClient, string url, string sha256, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            using var client = createClient();
            return Result.Ok(await Download(client, new Uri(url), sha256, maxBytes, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or TimeoutException or IOException)
        {
            return Result.Error<byte[]>($"The pinned file was not downloaded: {exception.Message}");
        }
    }

    /// <summary>Returns the content of a repository file after it passed its SHA-256.</summary>
    /// <exception cref="InvalidDataException">The content is over the limit or differs from its pin.</exception>
    /// <exception cref="InvalidOperationException">A symbolic link is on the path.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<byte[]> ReadFile(string repositoryRoot, RepositoryPath path, string sha256, int maxBytes, CancellationToken cancellationToken) =>
        Verified(await BoundedReader.ReadFile(path.ResolveUnder(repositoryRoot), maxBytes, cancellationToken).ConfigureAwait(false), sha256, maxBytes);

    /// <summary>Returns the content of a repository file when it matches its SHA-256.</summary>
    /// <param name="content">The content, or <see langword="null"/> when the file is larger than <paramref name="maxBytes"/>.</param>
    /// <param name="sha256">The pin.</param>
    /// <param name="maxBytes">The limit, for the message.</param>
    /// <exception cref="InvalidDataException">The content is over the limit or differs from its pin.</exception>
    public static byte[] Verified(byte[]? content, string sha256, int maxBytes) => content switch
    {
        null => throw new InvalidDataException($"The bundled file is larger than {maxBytes} bytes."),
        _ when SHA256.HashData(content).AsSpan().SequenceEqual(Convert.FromHexString(sha256)) => content,
        _ => throw new InvalidDataException("The bundled file does not match its pinned digest."),
    };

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
