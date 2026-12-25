using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>Reads the content of a release asset from its address or its repository file, and checks it against its SHA-256.</summary>
/// <param name="client">Sends the downloads.</param>
/// <param name="repositoryRoot">The absolute directory that local sources are relative to.</param>
/// <param name="maxBytes">The most bytes of one asset.</param>
internal sealed class ExternalContentSource(HttpClient client, string repositoryRoot, int maxBytes)
{
    /// <summary>Returns the content of <paramref name="entry"/> after it passed its pin.</summary>
    /// <exception cref="HttpRequestException">The download fails.</exception>
    /// <exception cref="InvalidDataException">The content is over the limit or differs from its pin.</exception>
    /// <exception cref="InvalidOperationException">A symbolic link is on the path of the repository file.</exception>
    /// <exception cref="IOException">The repository file cannot be read.</exception>
    /// <exception cref="TimeoutException">The download does not finish in time.</exception>
    public async Task<byte[]> Read(ExternalEntry entry, CancellationToken cancellationToken) =>
        entry.LocalSource is { } source
            ? await ReadLocal(source, entry.Sha256, cancellationToken).ConfigureAwait(false)
            : await PinnedAsset.Download(client, entry.Url, entry.Sha256, maxBytes, cancellationToken).ConfigureAwait(false);

    private async Task<byte[]> ReadLocal(RepositoryPath source, string sha256, CancellationToken cancellationToken)
    {
        var content = await BoundedReader.ReadFile(source.ResolveUnder(repositoryRoot), maxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException($"The bundled file is larger than {maxBytes} bytes.");
        return SHA256.HashData(content).AsSpan().SequenceEqual(Convert.FromHexString(sha256))
            ? content
            : throw new InvalidDataException("The bundled file does not match its pinned digest.");
    }
}
