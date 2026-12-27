using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>A validated external asset: where it comes from, its pins, and how it is checked and installed.</summary>
internal abstract class ExternalEntry
{
    /// <summary>The path below the home directory.</summary>
    public required RepositoryPath Target { get; init; }

    /// <summary>The address of the release asset.</summary>
    public required Uri Url { get; init; }

    /// <summary>The SHA-256 of the asset as it is published.</summary>
    public required string Sha256 { get; init; }

    /// <summary>The only platform that the asset is installed on, or <see langword="null"/> for every platform.</summary>
    public string? Platform { get; init; }

    /// <summary>The repository file that is used instead of a download, when there is one.</summary>
    public RepositoryPath? LocalSource { get; init; }

    /// <summary>Gets how the asset is installed.</summary>
    public abstract ExternalAssetKind Kind { get; }

    /// <summary>Gets the compression that the declaration names and an external program decodes, or <see langword="null"/>.</summary>
    public abstract ExternalCompression? Compression { get; }

    /// <summary>Gets the compressions that need an external program and that the content can have although the declaration does not name one.</summary>
    public virtual IReadOnlyList<ExternalCompression> UndeclaredCompressions => [];

    /// <summary>Returns the compression of the content that an external program decodes, or <see langword="null"/>.</summary>
    /// <param name="content">The published asset.</param>
    public virtual ExternalCompression? CompressionIn(ReadOnlySpan<byte> content) => Compression;

    /// <summary>Returns why nothing can be installed at <paramref name="path"/>, or <see langword="null"/>.</summary>
    public abstract string? Obstacle(string path);

    /// <summary>Reports whether <paramref name="path"/> holds the pinned installation. It reads only local files.</summary>
    public abstract Task<bool> IsInstalled(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Installs content that passed <see cref="Sha256"/> at <paramref name="path"/> after checking it against the installed pin.
    /// </summary>
    /// <returns>A note that names the kept previous tree, or <see langword="null"/>.</returns>
    /// <exception cref="InvalidDataException">The content is malformed, over a limit, or differs from the installed pin; nothing was replaced.</exception>
    /// <exception cref="InvalidOperationException">A program that decodes the content is missing.</exception>
    /// <exception cref="IOException">A file or directory cannot be written or moved.</exception>
    public abstract Task<string?> Install(string path, byte[] content, ExternalDecoder decoder, ExternalLimits limits, CancellationToken cancellationToken);
}
