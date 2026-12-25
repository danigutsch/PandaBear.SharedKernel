namespace SharedKernel.Packages;

/// <summary>One entry of <c>executables</c>.</summary>
internal sealed record ExternalExecutableDocument : ExternalAssetDocument
{
    /// <summary>The SHA-256 of the installed file.</summary>
    public required string InstalledSha256 { get; init; }

    /// <summary><c>raw</c>, <c>bz2</c>, <c>tar.gz</c> or <c>zip</c>.</summary>
    public required string Format { get; init; }

    /// <summary>The archive entry to install; required for <c>tar.gz</c> and <c>zip</c> and forbidden otherwise.</summary>
    public string? Member { get; init; }
}
