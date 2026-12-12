namespace SharedKernel.DocumentWorkflow;

/// <summary>Binds the version-one review encoding to one lineage, revision, and provenance.</summary>
/// <param name="LineageId">The document lineage.</param>
/// <param name="RevisionId">The revision identity.</param>
/// <param name="Number">The revision number in that lineage.</param>
/// <param name="Origin">The generation provenance.</param>
/// <param name="Content">The structured and branded content, including staff overrides.</param>
internal sealed record DocumentReviewFingerprint(Guid LineageId, Guid RevisionId, int Number, DocumentOrigin Origin, DocumentContent Content);
