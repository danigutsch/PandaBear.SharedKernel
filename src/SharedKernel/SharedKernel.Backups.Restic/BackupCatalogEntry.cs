using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>entries</c> in the catalog: a file or directory and where a new machine gets it from.</summary>
/// <param name="Name">The name of the entry in the report and on the command line, which is unique for the platform.</param>
/// <param name="Platform">The platform of the backup: <c>linux</c> for <c>sources</c> or <c>windows</c> for <c>windowsTask</c>.</param>
/// <param name="Path">The absolute path. On Linux it can be below <c>~/</c>.</param>
/// <param name="Source"><c>backup</c>, <c>declared</c>, or <c>excluded</c>.</param>
/// <param name="Recovery">How the entry is recovered when it is not in the backup, or <see langword="null"/>.</param>
/// <param name="Declaration">The file that declares the entry, relative to the repository root, or <see langword="null"/>.</param>
public sealed record BackupCatalogEntry(
    string Name, string Platform, string Path, string Source, string? Recovery = null, string? Declaration = null)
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
        _ when !BackupPlatform.IsKnown(Platform) => BackupPlatform.Problem,
        { Platform: BackupPlatform.Linux } when !BackupRules.IsHomeEntry(Path) => "path must be a path without * ? \\ : as an absolute path or below ~/.",
        { Platform: BackupPlatform.Windows } when !WindowsPath.IsAbsolute(Path) => "path must be an absolute Windows path.",
        { Source: not (Backup or Declared or Excluded) } => "source must be backup, declared, or excluded.",
        { Recovery: not null } when !BackupRules.IsText(Recovery, 1024) => "recovery must be one line of text.",
        { Declaration: not null, Source: not Declared } => "declaration needs the source declared.",
        { Declaration: not null } when !RepositoryPath.IsValid(Declaration) => "declaration must be a path relative to the repository root.",
        _ => null,
    };
}
