namespace SharedKernel.Packages;

/// <summary>One entry of <c>archives</c>.</summary>
internal sealed record ExternalArchiveDocument : ExternalAssetDocument
{
    /// <summary>The digest of the extracted tree.</summary>
    public required string TreeSha256 { get; init; }

    /// <summary>Optional. The digests of the layouts that the tool gives its own installed tree; 1 to 8.</summary>
    public string?[]? AcceptedTreeSha256 { get; init; }

    /// <summary>Optional. How many leading path segments are removed from every archive entry; 0 to 2.</summary>
    public int StripComponents { get; init; }

    /// <summary>Optional. <c>tar</c>, <c>tar.gz</c>, <c>tar.xz</c> or <c>tar.bz2</c>; detected from the content by default.</summary>
    public string? Format { get; init; }

    /// <summary>Optional. A file in the repository that is used instead of a download.</summary>
    public string? LocalSource { get; init; }

    /// <summary>Optional. Files in the tree that the tool writes itself.</summary>
    public string?[]? IgnoredFiles { get; init; }
}
