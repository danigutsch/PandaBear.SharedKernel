namespace SharedKernel.Backups.Restic;

/// <summary>The package managers of the catalog and the platforms that they install packages on.</summary>
internal static class PackageManagers
{
    /// <summary>Packages of any desktop platform that a file of the repository pins, so an entry says itself which platforms have them.</summary>
    public const string Pinned = "pinned";

    /// <summary>Reports whether a package manager installs packages on a platform.</summary>
    public static bool Reaches(string manager, string platform) => manager switch
    {
        "apt" or "flatpak" or "snap" => platform is BackupPlatform.Linux or BackupPlatform.Wsl,
        "brew" or "brew_cask" => platform is BackupPlatform.MacOS,
        "winget" => platform is BackupPlatform.Windows,
        "cargo" or "npm" => platform is BackupPlatform.Linux or BackupPlatform.Wsl or BackupPlatform.MacOS,
        BackupPlatform.Android => platform is BackupPlatform.Android,
        Pinned => platform is not BackupPlatform.Android,
        _ => false,
    };

    /// <summary>
    /// Reports whether a package on one platform means that the others of the package manager need an entry too. A pinned package says itself where it
    /// is, and snap is only on Linux.
    /// </summary>
    public static bool SharesSettings(string manager) => manager is not (Pinned or "snap");

    /// <summary>Returns the text that two spellings of one ID share. The ID of an Android app can be the address that it is installed from.</summary>
    public static string Normalize(string manager, string id) =>
        manager == BackupPlatform.Android && Uri.TryCreate(id, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri.TrimEnd('/') : id;

    /// <summary>Returns the first problem of the IDs by package manager, or <see langword="null"/>. It names only positions and known package managers.</summary>
    /// <param name="section">The property with the IDs.</param>
    /// <param name="packages">The IDs.</param>
    public static string? Problem(string section, IReadOnlyDictionary<string, IReadOnlyList<string>> packages)
    {
        if (packages.Count == 0)
        {
            return $"{section} must have a package manager.";
        }

        foreach (var (manager, ids) in packages)
        {
            if (!BackupPlatform.All.Any(platform => Reaches(manager, platform)))
            {
                return $"{section} has a package manager that is not supported.";
            }

            // WHY: JSON can hold a null list in spite of the type.
            if ((IReadOnlyList<string>?)ids is not { Count: > 0 })
            {
                return $"{section}.{manager} must have an ID.";
            }

            if (BackupRules.TextsProblem($"{section}.{manager}", ids) is { } problem)
            {
                return problem;
            }
        }

        return null;
    }
}
