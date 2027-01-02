using System.Text;
using SharedKernel.IO;
using SharedKernel.InputNormalization;

namespace SharedKernel.Repositories;

/// <summary>Compares write-once scaffold files to the current catalog without changing the repository.</summary>
public static class RepositorySeedDrift
{
    private const int MaxSeedBytes = 1024 * 1024;

    /// <summary>Reports each selected seed path and returns zero when every file matches.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="featureIds"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A render input or repository path is invalid, or a seed cannot be compared.</exception>
    public static async Task<int> Run(
        string rootPath,
        string? name,
        string? sdkVersion,
        IReadOnlyList<string> featureIds,
        TextWriter output,
        CancellationToken ct) =>
        await Run(rootPath, name, sdkVersion, featureIds, null, output, ct).ConfigureAwait(false);

    /// <summary>Compares selected write-once seeds, including a caller-supplied local .NET tool manifest.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="featureIds"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="InvalidOperationException">An input is invalid, or a seed cannot be compared.</exception>
    public static async Task<int> Run(
        string rootPath,
        string? name,
        string? sdkVersion,
        IReadOnlyList<string> featureIds,
        string? toolManifestSource,
        TextWriter output,
        CancellationToken ct) =>
        await RunWithSources(rootPath, name, sdkVersion, featureIds, new RepositoryPolicySources { ToolManifestSource = toolManifestSource }, output, ct).ConfigureAwait(false);

    /// <summary>Compares selected write-once files using the same tool manifest and NuGet feed policy as scaffold creation.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="featureIds"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="InvalidOperationException">An input is invalid, or a seed cannot be compared.</exception>
    public static async Task<int> RunWithSources(
        string rootPath,
        string? name,
        string? sdkVersion,
        IReadOnlyList<string> featureIds,
        RepositoryPolicySources? sources,
        TextWriter output,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(featureIds);
        ArgumentNullException.ThrowIfNull(output);
        var packs = await RepositoryPack.ReadAll(sources, ct).ConfigureAwait(false);
        if (featureIds.Count == 0 && packs.Count == 0)
        {
            throw new InvalidOperationException("select at least one --feature or --pack to compare.");
        }

        var features = ParseFeatures(featureIds);
        SdkVersion? sdk = null;
        if (sdkVersion is not null && !SdkVersion.TryParse(sdkVersion, out sdk))
        {
            throw new InvalidOperationException(
                $"invalid --sdk-version '{ControlCharacters.Escape(sdkVersion)}'. Use major.minor.patch, such as 10.0.100, with a major version of 6 or higher.");
        }

        if (sdk is null && NewRepositorySeeds.Features.FirstOrDefault(feature => feature.NeedsSdkVersion && features.Contains(feature)) is { } needsSdk)
        {
            throw new InvalidOperationException($"feature '{needsSdk.Id}' needs --sdk-version, such as --sdk-version 10.0.100.");
        }

        var root = Path.GetFullPath(rootPath);
        var repositoryName = name ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        if ((name is not null || features.Contains(RepositoryFeature.Agents) || packs.Count > 0) && !BaselineConfiguration.IsValidRepositoryName(repositoryName))
        {
            throw new InvalidOperationException("invalid --name. Use 1 to 100 letters, digits, '.', '-', or '_'.");
        }

        var hasDrift = false;
        var seeds = await NewRepositorySeeds.RenderWithSources(repositoryName, features, sdk, sources, ct).ConfigureAwait(false);
        var packFiles = await RepositoryPack.RenderAll(packs, repositoryName, sources, ct).ConfigureAwait(false);
        foreach (var (path, expected) in seeds.Concat(packFiles))
        {
            var actual = await ReadSeed(root, path, ct).ConfigureAwait(false);
            var status = actual switch
            {
                null => "missing",
                _ when actual == expected => "current",
                _ => "different",
            };
            hasDrift |= status != "current";
            await output.WriteLineAsync($"{status}: {path}".AsMemory(), ct).ConfigureAwait(false);
        }

        return hasDrift ? 1 : 0;
    }

    private static HashSet<RepositoryFeature> ParseFeatures(IReadOnlyList<string> featureIds)
    {
        HashSet<RepositoryFeature> features = [];
        foreach (var id in featureIds)
        {
            if (!RepositoryFeature.TryParse(id, out var feature) || !NewRepositorySeeds.Features.Contains(feature))
            {
                throw new InvalidOperationException(
                    $"unsupported seed feature '{ControlCharacters.Escape(id)}'. Choose from {string.Join(", ", NewRepositorySeeds.Features.Select(static candidate => candidate.Id))}.");
            }

            features.Add(feature);
        }

        return features;
    }

    private static async Task<string?> ReadSeed(string root, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var fullPath = RepositoryPath.Parse(path).ResolveUnder(root);
        if (Directory.Exists(fullPath))
        {
            throw new InvalidOperationException($"{path} is a directory.");
        }

        try
        {
            var bytes = await BoundedReader.ReadFile(fullPath, MaxSeedBytes, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"{path} exceeds the 1 MiB limit.");
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(RepositoryFile.WithoutUtf8ByteOrderMark(bytes).Span)
                .Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidOperationException($"{path} is not valid UTF-8.", exception);
        }
    }
}
