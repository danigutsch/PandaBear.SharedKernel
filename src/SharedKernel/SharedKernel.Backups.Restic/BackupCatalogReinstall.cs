namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>reinstallOnly</c>: a name whose packages are installed again and have no settings to recover.</summary>
/// <param name="Name">The name.</param>
/// <param name="Packages">The IDs of the packages by package manager.</param>
/// <param name="Platforms">The platforms, or <see langword="null"/> for every one that the package managers install on.</param>
internal sealed record BackupCatalogReinstall(
    string Name, IReadOnlyDictionary<string, IReadOnlyList<string>> Packages, IReadOnlyList<string>? Platforms = null)
{
    /// <summary>Gets the platforms that the packages are installed on.</summary>
    public IEnumerable<string> Targets => BackupPlatform.All.Where(platform => Platforms?.Contains(platform) != false && HasManager(platform));

    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    public string? Problem => this switch
    {
        _ when !BackupRules.IsText(Name, 128) => "name must be one line of at most 128 characters.",
        _ when PackageManagers.Problem("packages", Packages) is { } problem => problem,
        { Platforms: null } => Packages.ContainsKey(PackageManagers.Pinned) ? "platforms is required, because pinned does not say which platforms have the package." : null,
        { Platforms.Count: 0 } => "platforms must have a platform.",
        _ => PlatformProblem(Platforms) ?? ManagerProblem(Platforms),
    };

    private static string? PlatformProblem(IReadOnlyList<string> platforms) =>
        BackupRules.FirstProblem("platforms", platforms, static platform => BackupPlatform.All.Contains(platform) ? null : BackupPlatform.Expected, " ");

    private string? ManagerProblem(IReadOnlyList<string> platforms) =>
        BackupRules.FirstProblem("platforms", platforms, platform => HasManager(platform) ? null : "has none of the package managers.", " ")
            ?? (Packages.Keys.FirstOrDefault(manager => !platforms.Any(platform => PackageManagers.Reaches(manager, platform))) is { } manager
                ? $"packages.{manager} does not exist on the platforms."
                : null);

    private bool HasManager(string platform) => Packages.Keys.Any(manager => PackageManagers.Reaches(manager, platform));
}
