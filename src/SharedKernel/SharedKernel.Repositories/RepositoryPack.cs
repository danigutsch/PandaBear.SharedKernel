using SharedKernel.ConfigurationFiles;
using SharedKernel.DevContainers;
using SharedKernel.Forge;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>A directory of templates that <c>new</c> adds to a repository, so that another repository can own them.</summary>
/// <param name="Directory">The absolute path of the directory.</param>
/// <param name="Manifest">The validated manifest.</param>
internal sealed record RepositoryPack(string Directory, RepositoryPackManifest Manifest)
{
    /// <summary>The manifest in the directory of a pack.</summary>
    public const string ManifestName = "repo-pack.json";

    /// <summary>Reads and validates every pack and checks that the given values are the ones that the packs need.</summary>
    /// <exception cref="InvalidOperationException">A pack is not valid, or a value is missing, unknown or not of its kind.</exception>
    public static async Task<IReadOnlyList<RepositoryPack>> ReadAll(RepositoryPolicySources? sources, CancellationToken ct)
    {
        List<RepositoryPack> packs = [];
        foreach (var directory in sources?.Packs ?? [])
        {
            var fullPath = Path.GetFullPath(directory);
            var manifest = await JsonConfigurationFile.Read(fullPath, ManifestName, RepositoryPackJsonContext.Default.RepositoryPackManifest, ct).ConfigureAwait(false);
            Validate(manifest);
            packs.Add(new RepositoryPack(fullPath, manifest));
        }

        var given = sources?.PackValues ?? new Dictionary<string, string>();
        var declared = packs.SelectMany(static pack => pack.Manifest.Values).ToArray();
        if (given.Keys.FirstOrDefault(name => !declared.Any(value => value.Name == name)) is { } unknown)
        {
            throw new InvalidOperationException($"--pack-value {unknown}: no selected pack has this value.");
        }

        foreach (var value in declared)
        {
            RequireValue(value, given);
        }

        return packs;
    }

    /// <summary>Renders the files of every pack with the forge and the values of <paramref name="sources"/>.</summary>
    /// <exception cref="InvalidOperationException">A template is missing, too large, a link, not UTF-8, or names an unknown value.</exception>
    public static async Task<IReadOnlyList<(string Path, string Content)>> RenderAll(
        IReadOnlyList<RepositoryPack> packs, string repositoryName, RepositoryPolicySources? sources, CancellationToken ct)
    {
        List<(string Path, string Content)> files = [];
        foreach (var pack in packs)
        {
            files.AddRange(await pack.Render(repositoryName, sources?.Forge, sources?.PackValues ?? new Dictionary<string, string>(), ct).ConfigureAwait(false));
        }

        return files;
    }

    /// <summary>Renders the files for a repository.</summary>
    /// <param name="repositoryName">The value of <c>@@repositoryName@@</c>.</param>
    /// <param name="forge">The forge of the repository, or <see langword="null"/> to leave out the files that need one.</param>
    /// <param name="values">The values of the caller.</param>
    /// <param name="ct">A cancellation token.</param>
    /// <returns>Each path and its content with LF line endings and a final newline.</returns>
    /// <exception cref="InvalidOperationException">A template is missing, too large, a link, not UTF-8, or names an unknown value.</exception>
    public async Task<IReadOnlyList<(string Path, string Content)>> Render(
        string repositoryName, ForgeKind? forge, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        List<(string Path, string Content)> files = [];
        foreach (var file in Manifest.Files.Where(file => file.Forge is null || ForgeOf(file.Forge) == forge))
        {
            var path = file.Path.Replace("@@repositoryName@@", repositoryName, StringComparison.Ordinal);
            Require(BaselineConfiguration.IsSafePath(path), $"$.files: path {path} " + BaselineConfiguration.PathRule);
            var template = await BaselinePlanner.ReadSourceText(RepositoryPath.Parse(file.Source).ResolveUnder(Directory), path, file.Source, ct).ConfigureAwait(false);
            var content = BaselinePlanner.Substitute(path, template, name =>
                name == "repositoryName" ? repositoryName
                : Manifest.Values.Any(value => value.Name == name) ? values[name]
                : null);
            files.Add((path, content.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n"));
        }

        return files;
    }

    private static ForgeKind? ForgeOf(string id) => id switch
    {
        "github" => ForgeKind.GitHub,
        "forgejo" => ForgeKind.Forgejo,
        _ => null,
    };

    private static void Validate(RepositoryPackManifest manifest)
    {
        Require(manifest.Version == 1, "$.version must be 1.");
        Require(BaselineConfiguration.IsValidRepositoryName(manifest.Id), "$.id must be 1 to 100 letters, digits, '.', '-', or '_'.");
        Require(manifest.Language is null || RepositoryLanguage.TryParse(manifest.Language, out _), "$.language must be one of " + string.Join(", ", RepositoryLanguage.All.Select(static language => language.Id)) + ".");
        foreach (var file in manifest.Files)
        {
            Require(RepositoryPath.IsValid(file.Source), "$.files: source must be a relative path with '/' separators and without empty, '.', or '..' segments.");
            Require(BaselineConfiguration.IsSafePath(file.Path), "$.files: path " + BaselineConfiguration.PathRule);
            Require(file.Forge is null || ForgeOf(file.Forge) is not null, "$.files: forge must be github or forgejo.");
        }

        foreach (var value in manifest.Values)
        {
            Require(value.Name.Length > 0 && value.Name.All(char.IsAsciiLetter) && value.Name != "repositoryName", "$.values: name must have ASCII letters only, and repositoryName is taken.");
            Require(value.Kind is RepositoryPackValue.Text or RepositoryPackValue.Image or RepositoryPackValue.Commit, "$.values: kind must be text, image or commit.");
        }

        Require(manifest.Values.DistinctBy(static value => value.Name).Count() == manifest.Values.Count, "$.values: a name is repeated.");
        if (manifest.RequiredChecks.Count > 0 && new BranchProtection(manifest.RequiredChecks).FindError() is { } problem)
        {
            throw new InvalidOperationException($"{ManifestName}: {problem.Replace("$.branchProtection", "$", StringComparison.Ordinal)}");
        }

        if (manifest.Labels.Count > 0)
        {
            LockAndLabelValidation.Validate(manifest.Labels);
        }
    }

    private static void RequireValue(RepositoryPackValue value, IReadOnlyDictionary<string, string> given)
    {
        if (!given.TryGetValue(value.Name, out var text) || string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException($"--pack-value {value.Name}=<value> is required: {value.Description}");
        }

        if (value.Kind == RepositoryPackValue.Image && !DevcontainerImageConfiguration.IsDigestPinned(text))
        {
            throw new InvalidOperationException($"--pack-value {value.Name} must be an image pinned by digest: @sha256: and 64 lowercase hexadecimal digits.");
        }

        if (value.Kind == RepositoryPackValue.Commit && !ForgeCiProfile.IsFullCommitSha(text))
        {
            throw new InvalidOperationException($"--pack-value {value.Name} must be a full commit SHA: 40 lowercase hexadecimal digits.");
        }

        // WHY: The templates are often JSON or YAML, where these characters end a quoted value.
        if (text.Any(static character => char.IsControl(character) || character is '"' or '\\'))
        {
            throw new InvalidOperationException($"--pack-value {value.Name} must not have quotes, backslashes or control characters.");
        }
    }

    private static void Require(bool isValid, string problem)
    {
        if (!isValid)
        {
            throw new InvalidOperationException($"{ManifestName}: {problem}");
        }
    }
}
