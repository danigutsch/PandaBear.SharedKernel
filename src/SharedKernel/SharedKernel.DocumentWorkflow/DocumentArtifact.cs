namespace SharedKernel.DocumentWorkflow;

/// <summary>Records the provenance of the immutable artifact sealed for a finalized revision.</summary>
/// <param name="Reference">The opaque private handle returned by the artifact store.</param>
/// <param name="Name">The safe artifact name, built from opaque identifiers only.</param>
/// <param name="Length">The byte length of the stored artifact.</param>
/// <param name="Sha256">The lowercase hexadecimal SHA-256 digest of the stored artifact.</param>
/// <param name="MediaType">The media type of the stored artifact.</param>
/// <param name="RendererVersion">The version of the renderer that produced the artifact.</param>
/// <param name="RetentionPolicyId">The identifier of the host retention policy that covers the artifact.</param>
public sealed record DocumentArtifact(
    string Reference,
    string Name,
    int Length,
    string Sha256,
    string MediaType,
    string RendererVersion,
    string RetentionPolicyId)
{
    /// <summary>The maximum length of the artifact handle.</summary>
    public const int MaximumReferenceLength = 1024;

    /// <summary>The maximum length of the artifact name and the renderer version.</summary>
    public const int MaximumNameLength = 256;

    /// <summary>The maximum length of the media type and the retention policy identifier.</summary>
    public const int MaximumMediaTypeLength = 128;

    /// <summary>The length of a hexadecimal SHA-256 digest.</summary>
    public const int Sha256Length = 64;

    /// <summary>Returns a diagnostic representation without the storage handle.</summary>
    /// <returns>The redacted representation.</returns>
    public override string ToString() => $"{nameof(DocumentArtifact)} [redacted]";

    /// <summary>Returns whether every provenance value is present, bounded and well formed.</summary>
    internal bool IsComplete =>
        DocumentIdentifier.IsBounded(Reference, MaximumReferenceLength) && DocumentIdentifier.IsBounded(Name, MaximumNameLength) &&
        Length > 0 && Sha256 is { Length: Sha256Length } && Sha256.All(char.IsAsciiHexDigitLower) &&
        DocumentIdentifier.IsBounded(MediaType, MaximumMediaTypeLength) && DocumentIdentifier.IsBounded(RendererVersion, MaximumNameLength) &&
        DocumentIdentifier.IsBounded(RetentionPolicyId, MaximumMediaTypeLength);
}
