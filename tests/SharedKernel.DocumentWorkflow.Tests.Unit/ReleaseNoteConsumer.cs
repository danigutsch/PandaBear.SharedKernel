using System.Text;

namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Supplies a neutral release-note source, a three-section template, and an in-memory artifact store.</summary>
internal sealed class ReleaseNoteConsumer : IDocumentSource<string>, IDocumentTemplate<string>, IDocumentArtifactStore
{
    private readonly Dictionary<string, string> artifacts = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the current application source data.</summary>
    public string BuildNumber { get; set; } = "19";

    /// <summary>Gets or sets the generated summary text.</summary>
    public string Summary { get; set; } = "Ready for review";

    /// <inheritdoc />
    public string TemplateId => "release-note";

    /// <inheritdoc />
    public string TemplateVersion { get; set; } = "1";

    /// <summary>Gets or sets the available source version.</summary>
    public string SourceVersion { get; set; } = "build-1";

    /// <summary>Gets the number of distinct stored artifacts.</summary>
    public int ArtifactCount => artifacts.Count;

    /// <summary>Gets or sets whether the fixture changes the source after storage.</summary>
    public bool ChangeSourceAfterArtifactWrite { get; set; }

    /// <summary>Gets or sets whether storage returns a transient failure.</summary>
    public bool ArtifactStoreUnavailable { get; set; }

    /// <summary>Gets or sets whether reading the source returns a transient failure.</summary>
    public bool SourceUnavailable { get; set; }

    /// <summary>Gets or sets whether the source becomes unavailable after storage.</summary>
    public bool LoseSourceAfterArtifactWrite { get; set; }

    /// <summary>Gets or sets the handle returned instead of the generated one.</summary>
    public string? ReturnedHandle { get; set; }

    /// <summary>Gets the name of the most recently stored artifact.</summary>
    public string? StoredArtifactName { get; private set; }

    /// <inheritdoc />
    public ValueTask<Result<(string Version, string Data)>> Read(Guid sourceId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (SourceUnavailable)
        {
            return ValueTask.FromResult(Result.Unavailable<(string Version, string Data)>("The release source is unavailable."));
        }

        return ValueTask.FromResult(Result.Ok((SourceVersion, BuildNumber)));
    }

    /// <inheritdoc />
    public DocumentContent Create(string source) => new(
        "en",
        "Release note",
        [
            new DocumentContentSection("Build results",
            [
                new("build-number", "Build number", source, DocumentPrivacyClassification.Operational, false),
                new("summary", "Summary", Summary, DocumentPrivacyClassification.Public, true),
            ]),
            new DocumentContentSection("Terms",
            [
                new("term-support", "Support", "Supported for twelve months.", DocumentPrivacyClassification.Public, false),
            ]),
            new DocumentContentSection("Terms evidence",
            [
                new("terms-version", "Terms version", $"{TemplateId} version {TemplateVersion}", DocumentPrivacyClassification.Operational, false),
            ]),
        ],
        new DocumentBrandingSnapshot("1", "Release office", null));

    /// <summary>Reads a historical artifact by its immutable handle.</summary>
    public string ReadArtifact(string handle) => artifacts[handle];

    /// <inheritdoc />
    public ValueTask<Result<string>> Write(DocumentArtifactWrite artifact, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (ArtifactStoreUnavailable)
        {
            return ValueTask.FromResult(Result.Unavailable<string>("Artifact storage is unavailable."));
        }

        var format = Uri.EscapeDataString(artifact.MediaType);
        var handle = $"{artifact.RevisionId:N}/{artifact.Reviewed.Number}/{artifact.Reviewed.ContentHash}/{artifact.Sha256}/{format}";
        var text = Encoding.UTF8.GetString(artifact.Content.Span);
        if (artifacts.TryGetValue(handle, out var previous) && !string.Equals(previous, text, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(Result.Conflict<string>("The artifact already exists with other content."));
        }

        artifacts.TryAdd(handle, text);
        StoredArtifactName = artifact.Name;
        SourceUnavailable = LoseSourceAfterArtifactWrite;
        if (ChangeSourceAfterArtifactWrite)
        {
            SourceVersion = "build-2";
        }

        return ValueTask.FromResult(Result.Ok(ReturnedHandle ?? handle));
    }
}
