using System.IO.Compression;
using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>An asset that is installed as one executable file.</summary>
internal sealed class ExternalExecutable : ExternalEntry
{
    /// <summary>The format of an asset that is the executable itself.</summary>
    public const string Raw = "raw";

    /// <summary>The format of a bzip2-compressed executable.</summary>
    public const string Bzip2 = "bz2";

    /// <summary>The format of an executable in a gzip-compressed tar archive.</summary>
    public const string TarGzip = "tar.gz";

    /// <summary>The format of an executable in a ZIP archive.</summary>
    public const string Zip = "zip";

    private const UnixFileMode Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    /// <summary>The SHA-256 of the installed file.</summary>
    public required string InstalledSha256 { get; init; }

    /// <summary>The declared format.</summary>
    public required string Format { get; init; }

    /// <summary>The archive entry to install; empty for a format without entries.</summary>
    public string Member { get; init; } = string.Empty;

    /// <inheritdoc />
    public override ExternalAssetKind Kind => ExternalAssetKind.Executable;

    /// <inheritdoc />
    public override ExternalCompression? Compression => Format == Bzip2 ? ExternalCompression.Bzip2 : null;

    /// <inheritdoc />
    public override string? Obstacle(string path) => Directory.Exists(path) ? "The target is a directory; an executable needs a file." : null;

    /// <inheritdoc />
    public override async Task<bool> IsInstalled(string path, CancellationToken cancellationToken) =>
        await InstalledExecutable.Matches(path, InstalledSha256, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public override async Task<string?> Install(string path, byte[] content, ExternalDecoder decoder, ExternalLimits limits, CancellationToken cancellationToken)
    {
        var executable = Format switch
        {
            Bzip2 => await decoder.Decode(ExternalCompression.Bzip2, content, limits.ExecutableBytes, ReadDecoded, cancellationToken).ConfigureAwait(false),
            TarGzip => await ReadTarMember(content, Member, limits.ExecutableBytes, cancellationToken).ConfigureAwait(false),
            Zip => await ZipMember.Read(content, Member, limits.ExecutableBytes, cancellationToken).ConfigureAwait(false),
            _ => content,
        };
        await InstalledExecutable.Replace(path, executable, InstalledSha256, Mode, cancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async Task<byte[]> ReadDecoded(Stream decoded, CancellationToken cancellationToken)
    {
        var executable = new byte[decoded.Length];
        await decoded.ReadExactlyAsync(executable, cancellationToken).ConfigureAwait(false);
        return executable;
    }

    private static async Task<byte[]> ReadTarMember(byte[] content, string member, int maxBytes, CancellationToken cancellationToken)
    {
        using var input = new MemoryStream(content, writable: false);
        using var executable = new MemoryStream();
        var tar = new GZipStream(input, CompressionMode.Decompress);
        await using (tar.ConfigureAwait(false))
        {
            await TarContent.CopyFile(tar, member, executable, maxBytes, cancellationToken).ConfigureAwait(false);
        }

        return executable.ToArray();
    }
}
