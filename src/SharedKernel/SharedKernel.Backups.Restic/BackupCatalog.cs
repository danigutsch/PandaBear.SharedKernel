using SharedKernel.ConfigurationFiles;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// The catalog in <c>.config/sharedkernel-backup-catalog.json</c>: where a new machine gets each file from. <see cref="Check"/> compares it with
/// the backups that <see cref="BackupsConfiguration"/> declares. It reads no backup, and only the declared home directories, never that of the caller.
/// </summary>
public sealed class BackupCatalog
{
    /// <summary>The path of the catalog relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-backup-catalog.json";

    private readonly BackupCatalogDocument _document;

    private BackupCatalog(BackupCatalogDocument document)
    {
        _document = document;
    }

    /// <summary>Gets the entries.</summary>
    public IReadOnlyList<BackupCatalogEntry> Entries => _document.Entries;

    /// <summary>Reads and validates the catalog under <paramref name="root"/> without following symbolic links.</summary>
    /// <param name="root">The repository root directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated catalog.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The file is missing, larger than 1 MiB, or not a valid catalog of version 1.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    public static async Task<BackupCatalog> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var document = await JsonConfigurationFile.Read(
            root, RelativePath, BackupsJsonContext.Default.BackupCatalogDocument, cancellationToken).ConfigureAwait(false);
        return document.Problem is { } problem
            ? throw new InvalidOperationException($"{RelativePath}: $.{problem}")
            : new BackupCatalog(document);
    }

    /// <summary>Compares the catalog with the declared backups.</summary>
    /// <param name="root">The repository root, which the declarations and the exclude files are relative to.</param>
    /// <param name="configuration">The declared backups.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Every problem, or one finding that the check passed.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An exclude file cannot be used, a pattern of a backup is not supported, or a path needs a home directory that no source declares.
    /// </exception>
    public async Task<IReadOnlyList<BackupFinding>> Check(string root, BackupsConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(configuration);
        var jobs = await BackupJob.Read(root, configuration, cancellationToken).ConfigureAwait(false);
        var findings = new CatalogCheck(root, _document, configuration, jobs).Problems().ToArray();
        return findings.Length > 0 ? findings : [new BackupFinding("catalog", BackupVerdict.Passed, "The catalog agrees with the declared backups.")];
    }
}
