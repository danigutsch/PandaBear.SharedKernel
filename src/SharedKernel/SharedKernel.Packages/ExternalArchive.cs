using System.IO.Compression;
using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>An archive that is installed as a complete directory tree.</summary>
internal sealed class ExternalArchive : ExternalEntry
{
    /// <summary>The uncompressed format.</summary>
    public const string Tar = "tar";

    /// <summary>The gzip-compressed format.</summary>
    public const string TarGzip = "tar.gz";

    /// <summary>The xz-compressed format.</summary>
    public const string TarXz = "tar.xz";

    /// <summary>The bzip2-compressed format.</summary>
    public const string TarBzip2 = "tar.bz2";

    /// <summary>The digest of the extracted tree.</summary>
    public required string TreeSha256 { get; init; }

    /// <summary>The digests of an installed tree that also count as installed. They never apply to a tree that was just extracted.</summary>
    public IReadOnlyList<string> AcceptedTreeSha256 { get; init; } = [];

    /// <summary>How many leading path segments are removed from every entry.</summary>
    public int StripComponents { get; init; }

    /// <summary>The declared format, or <see langword="null"/> to detect it from the content.</summary>
    public string? Format { get; init; }

    /// <summary>The files in the tree that are not part of the digest.</summary>
    public IReadOnlyList<string> IgnoredFiles { get; init; } = [];

    /// <inheritdoc />
    public override ExternalAssetKind Kind => ExternalAssetKind.Archive;

    /// <inheritdoc />
    public override ExternalCompression? Compression => CompressionOf(Format);

    /// <inheritdoc />
    public override IReadOnlyList<ExternalCompression> UndeclaredCompressions => Format is null ? [ExternalCompression.Xz, ExternalCompression.Bzip2] : [];

    /// <inheritdoc />
    public override ExternalCompression? CompressionIn(ReadOnlySpan<byte> content) => CompressionOf(Format ?? Detect(content));

    /// <inheritdoc />
    public override string? Obstacle(string path) => File.Exists(path) ? "The target is a file; an archive needs a directory." : null;

    /// <inheritdoc />
    public override async Task<bool> IsInstalled(string path, CancellationToken cancellationToken)
    {
        var directory = new DirectoryInfo(path);
        if (!directory.Exists || directory.LinkTarget is not null)
        {
            return false;
        }

        var actual = await FileTree.Digest(path, IgnoredFiles, cancellationToken).ConfigureAwait(false);
        return AcceptedTreeSha256.Prepend(TreeSha256).Contains(actual, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The archive is extracted into a new directory beside the target, so publishing it is a rename on one volume, and that
    /// directory is deleted on every failure. The previous tree is moved aside and kept.
    /// </remarks>
    public override async Task<string?> Install(string path, byte[] content, ExternalDecoder decoder, ExternalLimits limits, CancellationToken cancellationToken)
    {
        var staging = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.staging-{Guid.NewGuid():N}");
        try
        {
            await Unpack(content, staging, decoder, limits, cancellationToken).ConfigureAwait(false);
            var actual = await FileTree.Digest(staging, IgnoredFiles, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(actual, TreeSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"The extracted tree does not match its pinned treeSha256; its digest is {actual}.");
            }

            return FileTree.Replace(staging, path) is { } previous ? $"previous tree kept at {previous}" : null;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    private static ExternalCompression? CompressionOf(string? format) => format switch
    {
        TarXz => ExternalCompression.Xz,
        TarBzip2 => ExternalCompression.Bzip2,
        _ => null,
    };

    private static string Detect(ReadOnlySpan<byte> content) => content switch
    {
        [0x1f, 0x8b, ..] => TarGzip,
        [0xfd, 0x37, 0x7a, 0x58, 0x5a, 0x00, ..] => TarXz,
        [0x42, 0x5a, 0x68, ..] => TarBzip2,
        _ => Tar,
    };

    private async Task Unpack(byte[] content, string directory, ExternalDecoder decoder, ExternalLimits limits, CancellationToken cancellationToken)
    {
        if (CompressionIn(content) is { } compression)
        {
            await decoder.Decode(
                compression,
                content,
                limits.ExpandedBytes,
                async (tar, token) =>
                {
                    await Extract(tar, directory, limits, token).ConfigureAwait(false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        using var input = new MemoryStream(content, writable: false);
        if ((Format ?? Detect(content)) == Tar)
        {
            await Extract(input, directory, limits, cancellationToken).ConfigureAwait(false);
            return;
        }

        var gzip = new GZipStream(input, CompressionMode.Decompress);
        await using (gzip.ConfigureAwait(false))
        {
            await Extract(gzip, directory, limits, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task Extract(Stream tar, string directory, ExternalLimits limits, CancellationToken cancellationToken) =>
        await TarContent.Extract(
            tar,
            directory,
            new TarExtraction(limits.ExpandedBytes, limits.Entries) { StripComponents = StripComponents, SymbolicLinks = true },
            cancellationToken).ConfigureAwait(false);
}
