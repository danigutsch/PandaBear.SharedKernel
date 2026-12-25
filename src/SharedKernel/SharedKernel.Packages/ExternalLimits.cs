namespace SharedKernel.Packages;

/// <summary>The sizes above which an external asset is refused.</summary>
/// <param name="DownloadBytes">The most bytes of a release asset as it is published.</param>
/// <param name="ExpandedBytes">The most bytes of a decompressed archive and of the files it extracts.</param>
/// <param name="Entries">The most entries of an archive.</param>
/// <param name="ExecutableBytes">The most bytes of an installed executable.</param>
internal sealed record ExternalLimits(int DownloadBytes, long ExpandedBytes, int Entries, int ExecutableBytes)
{
    /// <summary>Gets the limits that every installation uses.</summary>
    public static ExternalLimits Default { get; } = new(PinnedAsset.MaxBytes, 1024L * 1024 * 1024, 65_536, 256 * 1024 * 1024);
}
