using System.Security.Cryptography;
using SharedKernel.Review;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Describes the bounded renderer output to store immutably for an approved revision.</summary>
public sealed class DocumentArtifactWrite
{
    /// <summary>Captures one artifact write for the approved revision.</summary>
    /// <param name="revision">The approved revision that produced the artifact.</param>
    /// <param name="name">The safe artifact name.</param>
    /// <param name="mediaType">The host-selected media type.</param>
    /// <param name="content">The renderer output supplied for the duration of the write.</param>
    internal DocumentArtifactWrite(DocumentRevision revision, string name, string mediaType, ReadOnlyMemory<byte> content)
    {
        LineageId = revision.LineageId;
        RevisionId = revision.Id;
        RevisionNumber = revision.Number;
        Reviewed = revision.Review.Revision;
        Name = name;
        MediaType = mediaType;
        Content = content;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(content.Span));
    }

    /// <summary>Gets the document lineage that owns the artifact.</summary>
    public Guid LineageId { get; }

    /// <summary>Gets the revision that owns the artifact.</summary>
    public Guid RevisionId { get; }

    /// <summary>Gets the number of the revision within its lineage.</summary>
    public int RevisionNumber { get; }

    /// <summary>Gets the exact approved snapshot used to render the artifact.</summary>
    public ReviewRevision Reviewed { get; }

    /// <summary>Gets the safe artifact name built from opaque identifiers.</summary>
    public string Name { get; }

    /// <summary>Gets the host-configured media type.</summary>
    public string MediaType { get; }

    /// <summary>Gets the lowercase hexadecimal SHA-256 digest of the renderer output.</summary>
    public string Sha256 { get; }

    /// <summary>Gets the bytes available for the write operation.</summary>
    public ReadOnlyMemory<byte> Content { get; }
}
