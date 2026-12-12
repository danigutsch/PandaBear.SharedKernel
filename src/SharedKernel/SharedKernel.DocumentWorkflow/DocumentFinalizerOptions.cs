namespace SharedKernel.DocumentWorkflow;

/// <summary>Configures the format, provenance and size limit of finalized artifacts.</summary>
public sealed class DocumentFinalizerOptions
{
    private const int MaximumExtensionLength = 16;

    /// <summary>Creates the artifact policy of a finalizer.</summary>
    /// <param name="mediaType">The media type of the renderer output.</param>
    /// <param name="fileExtension">The extension of the safe artifact name, including the leading dot.</param>
    /// <param name="rendererVersion">The version of the renderer recorded with each artifact.</param>
    /// <param name="retentionPolicyId">The identifier of the host retention policy recorded with each artifact.</param>
    /// <param name="maximumArtifactBytes">The maximum accepted output length.</param>
    /// <exception cref="ArgumentNullException">Thrown when a text value is null.</exception>
    /// <exception cref="ArgumentException">Thrown when a text value is blank, too long or, for the extension, not a dot followed by letters or digits.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the output limit is not positive.</exception>
    public DocumentFinalizerOptions(
        string mediaType, string fileExtension, string rendererVersion, string retentionPolicyId, int maximumArtifactBytes)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        ArgumentNullException.ThrowIfNull(fileExtension);
        ArgumentNullException.ThrowIfNull(rendererVersion);
        ArgumentNullException.ThrowIfNull(retentionPolicyId);
        Require(DocumentIdentifier.IsBounded(mediaType, DocumentArtifact.MaximumMediaTypeLength), nameof(mediaType));
        Require(fileExtension.Length is > 1 and <= MaximumExtensionLength && fileExtension[0] == '.' &&
            fileExtension.Skip(1).All(char.IsAsciiLetterOrDigit), nameof(fileExtension));
        Require(DocumentIdentifier.IsBounded(rendererVersion, DocumentArtifact.MaximumNameLength), nameof(rendererVersion));
        Require(DocumentIdentifier.IsBounded(retentionPolicyId, DocumentArtifact.MaximumMediaTypeLength), nameof(retentionPolicyId));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumArtifactBytes);
        MediaType = mediaType;
        FileExtension = fileExtension;
        RendererVersion = rendererVersion;
        RetentionPolicyId = retentionPolicyId;
        MaximumArtifactBytes = maximumArtifactBytes;
    }

    /// <summary>Gets the media type of the renderer output.</summary>
    public string MediaType { get; }

    /// <summary>Gets the extension of the safe artifact name.</summary>
    public string FileExtension { get; }

    /// <summary>Gets the renderer version recorded with each artifact.</summary>
    public string RendererVersion { get; }

    /// <summary>Gets the retention policy identifier recorded with each artifact.</summary>
    public string RetentionPolicyId { get; }

    /// <summary>Gets the maximum accepted output length.</summary>
    public int MaximumArtifactBytes { get; }

    private static void Require(bool valid, string parameterName)
    {
        if (!valid)
        {
            throw new ArgumentException("The artifact setting is blank, too long, or malformed.", parameterName);
        }
    }
}
