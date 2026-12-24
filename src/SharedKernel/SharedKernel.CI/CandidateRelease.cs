using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>Reads what a move to a published candidate needs from its release before anything is written.</summary>
internal static class CandidateRelease
{
    private const string ManifestName = "candidate.json";
    private const int MaxSdkPinBytes = 1024 * 1024;

    /// <summary>
    /// Downloads and validates <c>candidate.json</c> of the release <c>v&lt;version&gt;</c>, and compares the consumer's
    /// <c>global.json</c> with the library's at the released revision when the request names where the forge serves it.
    /// </summary>
    /// <returns>The manifest bytes, its identity, and a note when the SDK pins differ or could not be compared.</returns>
    /// <exception cref="InvalidDataException">The manifest is not valid or is of another version.</exception>
    /// <exception cref="HttpRequestException">The manifest could not be downloaded.</exception>
    public static async Task<(byte[] Manifest, CandidatePin Released, string? SdkNote)> Read(
        CandidateAdoptionRequest request, IReleaseAssets release, CandidateStagingServices services, CancellationToken ct)
    {
        using var http = CandidateStaging.CreateHttpClient(services.CreateHttpHandler(), services);
        var assets = new ReleaseAssetClient(http, services.TimeProvider, services.Limits);
        var uri = await release.Locate("v" + request.Version, ManifestName, ct).ConfigureAwait(false);
        var manifest = await Download(assets, uri, CandidatePin.MaxBytes, ct).ConfigureAwait(false);
        var released = CandidatePin.Parse(manifest, "The release manifest " + uri);
        if (!string.Equals(released.PackageVersion, request.Version, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"The release manifest {uri} is of version {released.PackageVersion}, not {ControlCharacters.Escape(request.Version)}.");
        }

        var sdkNote = request.RevisionFiles is null
            ? null
            : await CompareSdk(assets, new Uri(request.RevisionFiles, released.LibraryRevision + "/global.json"), released.LibraryRevision, request.Root, ct).ConfigureAwait(false);
        return (manifest, released, sdkNote);
    }

    private static async Task<byte[]> Download(ReleaseAssetClient assets, Uri uri, int maxBytes, CancellationToken ct)
    {
        using var content = new MemoryStream();
        await assets.Copy(uri, content, maxBytes, "the limit of " + DataSize.Format(maxBytes), ct).ConfigureAwait(false);
        return content.ToArray();
    }

    private static async Task<string?> CompareSdk(ReleaseAssetClient assets, Uri uri, string revision, string root, CancellationToken ct)
    {
        var path = Path.Combine(root, "global.json");
        if (!File.Exists(path))
        {
            return null;
        }

        var consumer = SdkLockstep.Parse(await BoundedFile.Read(path, MaxSdkPinBytes, path, ct).ConfigureAwait(false), path);
        (string? Version, string? RollForward) library;
        try
        {
            library = SdkLockstep.Parse(await Download(assets, uri, MaxSdkPinBytes, ct).ConfigureAwait(false), uri.AbsoluteUri);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or TimeoutException or InvalidDataException)
        {
            return "global.json was not compared with the library's: " + exception.Message;
        }

        return consumer == library
            ? null
            : $"global.json has {SdkLockstep.Describe(consumer)}, but the library at {revision} has {SdkLockstep.Describe(library)}; the command leaves global.json as it is.";
    }
}
