using System.Globalization;
using SharedKernel.DevContainers;
using SharedKernel.IO;
using SharedKernel.InputNormalization;

namespace SharedKernel.Repositories;

/// <summary>
/// Implements <c>new</c>: starts a repository from a language and features by planning a baseline in memory, writing
/// it and its consumer configuration in one rollback batch, and initializing Git.
/// </summary>
public static class RepositoryScaffold
{
    /// <summary>
    /// Previews the new repository, or with <paramref name="force"/> writes it. Any problem, including a conflict with an
    /// existing file or Git setting, writes nothing and returns 1, in a preview too.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="featureIds"/>, <paramref name="output"/> or <paramref name="error"/> is <see langword="null"/>.</exception>
    public static async Task<int> Run(
        string rootPath,
        string? name,
        string defaultBranch,
        string language,
        string? sdkVersion,
        IReadOnlyList<string> featureIds,
        bool force,
        TextWriter output,
        TextWriter error,
        CancellationToken ct) =>
        await Run(rootPath, name, defaultBranch, language, sdkVersion, featureIds, null, force, output, error, ct).ConfigureAwait(false);

    /// <summary>Previews or creates a repository, including any explicitly supplied write-once policy files.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="featureIds"/>, <paramref name="output"/> or <paramref name="error"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A policy source is missing, invalid, too large, or references a missing value.</exception>
    public static async Task<int> Run(
        string rootPath,
        string? name,
        string defaultBranch,
        string language,
        string? sdkVersion,
        IReadOnlyList<string> featureIds,
        RepositoryPolicySources? policySources,
        bool force,
        TextWriter output,
        TextWriter error,
        CancellationToken ct) =>
        await Run(rootPath, name, defaultBranch, language, sdkVersion, featureIds, policySources, null, force, output, error, ct).ConfigureAwait(false);

    /// <summary>Previews or creates a repository, including optional policy files and a digest-pinned Dev Container.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="featureIds"/>, <paramref name="output"/> or <paramref name="error"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A policy source is missing, invalid, too large, or references a missing value.</exception>
    public static async Task<int> Run(
        string rootPath,
        string? name,
        string defaultBranch,
        string language,
        string? sdkVersion,
        IReadOnlyList<string> featureIds,
        RepositoryPolicySources? policySources,
        string? devcontainerImage,
        bool force,
        TextWriter output,
        TextWriter error,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(featureIds);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var root = Path.GetFullPath(rootPath);
        if (!RepositoryLanguage.TryParse(language, out var repoLanguage))
        {
            await error.WriteLineAsync($"unknown language '{ControlCharacters.Escape(language)}'; the languages are: {string.Join(", ", RepositoryLanguage.All.Select(static l => l.Id))}.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        List<RepositoryFeature> features = [];
        foreach (var id in featureIds)
        {
            if (!RepositoryFeature.TryParse(id, out var feature))
            {
                await error.WriteLineAsync($"unknown feature '{ControlCharacters.Escape(id)}'; the features are: {string.Join(", ", RepositoryFeature.All.Select(static f => f.Id))}.".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            if (feature.RequiredLanguage is { } required && required != repoLanguage)
            {
                await error.WriteLineAsync($"feature '{feature.Id}' needs --language {required.Id}.".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            if (!features.Contains(feature))
            {
                features.Add(feature);
            }
        }

        if (features.Count == 0)
        {
            features.AddRange(RepositoryFeature.DefaultsFor(repoLanguage));
        }

        SdkVersion? sdk = null;
        if (sdkVersion is not null && !SdkVersion.TryParse(sdkVersion, out sdk))
        {
            await error.WriteLineAsync($"invalid --sdk-version '{ControlCharacters.Escape(sdkVersion)}'; use major.minor.patch, such as 10.0.100, with a major version of 6 or higher.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (features.FirstOrDefault(static f => f.NeedsSdkVersion) is { } needsSdk && sdk is null)
        {
            await error.WriteLineAsync($"feature '{needsSdk.Id}' needs --sdk-version, such as --sdk-version 10.0.100.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (features.Contains(RepositoryFeature.SdkBootstrap) && !features.Contains(RepositoryFeature.GlobalJson)
            && !File.Exists(Path.Combine(root, "global.json")))
        {
            await error.WriteLineAsync("feature 'sdk-bootstrap' requires global.json. Select 'global-json' with --sdk-version or supply an existing SDK pin."
                .AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var repositoryName = name ?? Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var devcontainerSelected = features.Contains(RepositoryFeature.Devcontainer);
        if (devcontainerSelected != (devcontainerImage is not null))
        {
            var reason = devcontainerSelected
                ? "feature 'devcontainer' needs --devcontainer-image."
                : "--devcontainer-image needs the devcontainer feature.";
            await error.WriteLineAsync(reason.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        string? devcontainerConfiguration = null;
        if (devcontainerSelected && !DevcontainerImageConfiguration.TryCreate(repositoryName, devcontainerImage, out devcontainerConfiguration))
        {
            await error.WriteLineAsync("invalid --devcontainer-image; provide a digest-pinned image with @sha256: and 64 lowercase hexadecimal digits."
                .AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var forge = policySources?.Forge;
        if (forge is null && policySources?.CiPolicySource is not null)
        {
            throw new InvalidOperationException("--ci-policy requires --forge.");
        }

        var baseline = NewRepositoryCatalog.Build(repositoryName, defaultBranch, repoLanguage, features, forge);
        if (baseline.FindError() is { } problem)
        {
            // WHY: The shared validation names JSON paths; this command takes options.
            var message = problem
                .Replace("$.baseline.repositoryName", "--name (the repository name)", StringComparison.Ordinal)
                .Replace("$.baseline.defaultBranch", "--branch", StringComparison.Ordinal);
            await error.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var configurationPath = Path.Combine(root, ConsumerConfigurationFile.RelativePath);
        if (File.Exists(configurationPath))
        {
            await error.WriteLineAsync($"{ConsumerConfigurationFile.RelativePath} already exists; use baseline apply for an existing repository.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var entries = await PlanEntries(root, baseline, ct).ConfigureAwait(false);
        var gitPath = Path.Combine(root, ".git");
        var hasRepository = Directory.Exists(gitPath) || File.Exists(gitPath);
        var settings = baseline.GitSettings.Count == 0
            ? []
            : hasRepository
                ? await BaselineGit.Plan(root, baseline.GitSettings, ct).ConfigureAwait(false)
                : [.. baseline.GitSettings.Select(static s => new BaselineGitEntry(s.Key, s.Value, BaselineStatus.Missing, s.OverwriteExisting))];

        var conflicts = entries.Where(static e => e.IsConflict).ToArray();
        var settingConflicts = settings.Where(static e => e.IsConflict).ToArray();
        foreach (var conflict in conflicts)
        {
            var reason = conflict.Status == BaselineStatus.Modified ? "was edited after the baseline wrote it" : "exists without the baseline marker";
            await error.WriteLineAsync($"conflict: {ControlCharacters.Escape(conflict.Path)} {reason}.".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var conflict in settingConflicts)
        {
            await error.WriteLineAsync($"conflict: git config {conflict.Key} is set to a different value.".AsMemory(), ct).ConfigureAwait(false);
        }

        if (conflicts.Length + settingConflicts.Length > 0)
        {
            return 1;
        }

        var packs = await RepositoryPack.ReadAll(policySources, ct).ConfigureAwait(false);
        if (packs.FirstOrDefault(pack => pack.Manifest.Language is { } needed && needed != repoLanguage.Id) is { } unfit)
        {
            await error.WriteLineAsync($"pack '{unfit.Manifest.Id}' needs --language {unfit.Manifest.Language}.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var policyFiles = await NewRepositoryPolicyFiles.Render(policySources, baseline, ct).ConfigureAwait(false);
        var seedFiles = await RenderSeeds(repositoryName, features, sdk, policySources, packs, policyFiles, ct).ConfigureAwait(false);
        if (devcontainerConfiguration is not null)
        {
            seedFiles = seedFiles.Append((".devcontainer/devcontainer.json", devcontainerConfiguration));
        }

        if (AddSeeds(root, entries, seedFiles) is { } seedConflict)
        {
            await error.WriteLineAsync($"conflict: {seedConflict}".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var configuration = NewRepositoryCatalog.Serialize(baseline, [.. packs.SelectMany(static pack => pack.Manifest.Labels)]);
        entries.Add(new BaselineEntry(ConsumerConfigurationFile.RelativePath, configurationPath, BaselineStatus.Missing, configuration, null, false));
        var changes = entries.Where(static e => e.Status != BaselineStatus.Current).ToArray();
        var settingChanges = settings.Where(static e => e.Status != BaselineStatus.Current).ToArray();

        if (force)
        {
            Directory.CreateDirectory(root);
            RepositoryBaseline.Write(root, changes);
            if (!hasRepository)
            {
                await BaselineGit.Init(root, defaultBranch, ct).ConfigureAwait(false);
            }

            foreach (var change in settingChanges)
            {
                await BaselineGit.Set(root, change, ct).ConfigureAwait(false);
            }
        }

        foreach (var change in changes)
        {
            await output.WriteLineAsync((force ? $"Created {ControlCharacters.Escape(change.Path)}." : $"preview: would create {ControlCharacters.Escape(change.Path)}.").AsMemory(), ct).ConfigureAwait(false);
        }

        if (!hasRepository)
        {
            await output.WriteLineAsync((force ? $"Ran git init -b {defaultBranch}." : $"preview: would run git init -b {defaultBranch}.").AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var change in settingChanges)
        {
            await output.WriteLineAsync((force ? $"Set git config {change.Key}." : $"preview: would set git config {change.Key}.").AsMemory(), ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync(
            (force
                ? string.Create(CultureInfo.InvariantCulture, $"{repositoryName}: {changes.Length} files created and {settingChanges.Length} git settings set.")
                : string.Create(CultureInfo.InvariantCulture, $"preview: {changes.Length} files and {settingChanges.Length} git settings would be created; --force writes them.")).AsMemory(),
            ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Adds the write-once files to the plan, or returns why one cannot be written.</summary>
    private static string? AddSeeds(string root, List<BaselineEntry> entries, IEnumerable<(string Path, string Content)> seedFiles)
    {
        foreach (var (path, content) in seedFiles)
        {
            var fullPath = RepositoryPath.Parse(path).ResolveUnder(root);
            if (FindConflict(entries, path, fullPath) is { } conflict)
            {
                return conflict;
            }

            entries.Add(new BaselineEntry(path, fullPath, BaselineStatus.Missing, content, null, false));
        }

        return null;
    }

    /// <summary>Returns why a write-once file cannot be written, or <see langword="null"/>.</summary>
    private static string? FindConflict(List<BaselineEntry> entries, string path, string fullPath)
    {
        if (string.Equals(path, ConsumerConfigurationFile.RelativePath, StringComparison.OrdinalIgnoreCase)
            || entries.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            return $"two of the selected features and packs write {path}.";
        }

        if (Path.Exists(fullPath))
        {
            return $"{path} exists; new writes it only when it is missing.";
        }

        return File.Exists(Path.GetDirectoryName(fullPath)) ? $"{path} needs a parent directory, but a file exists there." : null;
    }

    private static async Task<List<BaselineEntry>> PlanEntries(string root, BaselineConfiguration baseline, CancellationToken ct)
    {
        var planned = await BaselinePlanner.Plan(root, baseline, ct).ConfigureAwait(false);
        return planned.ToList();
    }

    private static async Task<IEnumerable<(string Path, string Content)>> RenderSeeds(
        string repositoryName, IReadOnlyCollection<RepositoryFeature> features, SdkVersion? sdk, RepositoryPolicySources? sources,
        IReadOnlyList<RepositoryPack> packs, IEnumerable<(string Path, string Content)> policyFiles, CancellationToken ct)
    {
        var rendered = await NewRepositorySeeds.RenderWithSources(repositoryName, features, sdk, sources, ct).ConfigureAwait(false);
        return [.. rendered, .. policyFiles, .. await RepositoryPack.RenderAll(packs, repositoryName, sources, ct).ConfigureAwait(false)];
    }
}
