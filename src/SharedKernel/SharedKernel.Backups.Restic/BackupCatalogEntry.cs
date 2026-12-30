using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>entries</c> in the catalog: a file or directory and where a new machine gets it from.</summary>
/// <param name="Name">The name of the entry in the report and on the command line, which is unique for the platform.</param>
/// <param name="Platform"><c>linux</c> or <c>wsl</c> for the backups of <c>sources</c>, <c>windows</c> for that of <c>windowsTask</c>, or <c>macos</c> or <c>android</c>, which have none.</param>
/// <param name="Path">The absolute path. It can be below <c>~/</c>, on Windows also <c>~\</c>. On Android it is any line of text.</param>
/// <param name="Source"><c>backup</c>, <c>declared</c>, or <c>excluded</c>.</param>
/// <param name="Recovery">How the entry is recovered when it is not in the backup, or <see langword="null"/>.</param>
/// <param name="Declaration">The file that declares the entry, relative to the repository root, or <see langword="null"/>.</param>
/// <param name="Check">How to verify what was recovered, or <see langword="null"/>.</param>
/// <param name="Packages">The IDs of the packages of the entry by package manager, or <see langword="null"/>.</param>
/// <param name="AbsentOn">Why the name has no entry for a platform, by platform, or <see langword="null"/>. The reason for <c>linux</c> is that for <c>wsl</c> too.</param>
public sealed record BackupCatalogEntry(
    string Name, string Platform, string Path, string Source, string? Recovery = null, string? Declaration = null,
    string? Check = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? Packages = null,
    IReadOnlyDictionary<string, string>? AbsentOn = null)
{
    /// <summary>The source of an entry that the backup holds.</summary>
    internal const string Backup = "backup";

    /// <summary>The source of an entry that a file of the repository declares.</summary>
    internal const string Declared = "declared";

    /// <summary>The source of an entry that the backup leaves out on purpose.</summary>
    internal const string Excluded = "excluded";

    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !BackupRules.IsText(Name, 128) => "name must be one line of at most 128 characters.",
        _ when !BackupPlatform.All.Contains(Platform) => "platform " + BackupPlatform.Expected,
        { Platform: BackupPlatform.Linux or BackupPlatform.Wsl } when !BackupRules.IsHomeEntry(Path) => "path must be a path without * ? \\ : as an absolute path or below ~/.",
        { Platform: BackupPlatform.Windows } when !WindowsPath.IsAbsoluteOrHome(Path) => "path must be an absolute Windows path or start with ~.",
        { Platform: BackupPlatform.MacOS } when !BackupRules.IsHomePath(Path) => "path must be an absolute path or below ~/.",
        { Platform: BackupPlatform.Android } when !BackupRules.IsText(Path, 1024) => "path must be one line of text.",
        { Source: not (Backup or Declared or Excluded) } => "source must be backup, declared, or excluded.",
        { Source: Backup } when BackupPlatform.OfBackup(Platform) is null => "source must be declared or excluded, because no backup can be declared for macos and android.",
        { Recovery: not null } when !BackupRules.IsText(Recovery, 1024) => "recovery must be one line of text.",
        { Declaration: not null, Source: not Declared } => "declaration needs the source declared.",
        { Declaration: not null } when !BackupRules.IsText(Declaration, 1024) || !RepositoryPath.IsValid(Declaration) => "declaration must be a path relative to the repository root.",
        { Check: not null } when !BackupRules.IsText(Check, 1024) => "check must be one line of text.",
        _ => PackagesProblem ?? AbsentOnProblem,
    };

    private string? PackagesProblem => Packages is null ? null
        : PackageManagers.Problem("packages", Packages)
            ?? (Packages.Keys.FirstOrDefault(manager => !PackageManagers.Reaches(manager, Platform)) is { } manager ? $"packages.{manager} does not exist on the platform." : null);

    private string? AbsentOnProblem => AbsentOn switch
    {
        null => null,
        { Count: 0 } => "absentOn must have a platform.",
        _ when !AbsentOn.Keys.All(static platform => platform != BackupPlatform.Wsl && BackupPlatform.All.Contains(platform)) => "absentOn must have only linux, windows, macos, or android.",
        _ => AbsentOn.Where(static reason => !BackupRules.IsText(reason.Value, 1024)).Select(static reason => $"absentOn.{reason.Key} must be one line of text.").FirstOrDefault(),
    };
}
