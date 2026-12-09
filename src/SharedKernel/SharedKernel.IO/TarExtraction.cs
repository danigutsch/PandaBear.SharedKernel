namespace SharedKernel.IO;

/// <summary>The limits and the layout <see cref="TarContent.Extract"/> applies to an archive.</summary>
/// <param name="maxBytes">The most file bytes the archive may expand to.</param>
/// <param name="maxEntries">The most files, directories and links the archive may hold.</param>
public sealed class TarExtraction(long maxBytes, int maxEntries)
{
    /// <summary>The most file bytes the archive may expand to.</summary>
    public long MaxBytes { get; } = maxBytes;

    /// <summary>The most files, directories and links the archive may hold.</summary>
    public int MaxEntries { get; } = maxEntries;

    /// <summary>
    /// The number of leading path segments removed from every entry, as <c>tar --strip-components</c> does.
    /// An entry with no remaining name is skipped. Each leading <c>./</c> counts as one segment.
    /// The default preserves the archive layout.
    /// </summary>
    public int StripComponents { get; init; }

    /// <summary>
    /// The top-level directory after any leading <c>./</c> components, checked before segments are stripped,
    /// or <see langword="null"/> (the default) to accept any top-level name.
    /// </summary>
    public string? Root { get; init; }

    /// <summary>
    /// Whether symbolic links are extracted. Only a relative link whose target stays inside the extraction directory
    /// without passing through another link is accepted. The default rejects every link.
    /// </summary>
    public bool SymbolicLinks { get; init; }
}
