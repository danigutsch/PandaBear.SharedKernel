using SharedKernel.ConfigurationFiles;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// The consumer policy in <c>.config/sharedkernel-backups.json</c>. <see cref="Read"/> validates every section; errors name the file and the
/// JSON path of the problem.
/// </summary>
public sealed class BackupsConfiguration
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-backups.json";

    /// <summary>The largest age in days that a declaration can allow.</summary>
    public const int MaxAgeLimit = 36500;

    private readonly BackupsDocument _document;

    private BackupsConfiguration(BackupsDocument document)
    {
        _document = document;
    }

    /// <summary>Gets the pinned restic of the checks, or <see langword="null"/> when the file declares none.</summary>
    public ResticDeclaration? Restic => _document.Restic;

    /// <summary>Gets the largest age in days of a snapshot for which nothing else is declared.</summary>
    public int MaxAgeDays => _document.MaxAgeDays;

    /// <summary>Gets the backup sources of the current machine.</summary>
    public IReadOnlyList<BackupSourceDeclaration> Sources => _document.Sources ?? [];

    /// <summary>Gets the fleet, or <see langword="null"/> when the file has none.</summary>
    public FleetDeclaration? Fleet => _document.Fleet;

    /// <summary>Gets the scheduled backup of a Windows machine, or <see langword="null"/> when the file has none.</summary>
    public WindowsTaskDeclaration? WindowsTask => _document.WindowsTask;

    /// <summary>Gets the report of a backup to check, or <see langword="null"/> when the file has none.</summary>
    public BackupReportDeclaration? Report => _document.Report;

    /// <summary>Reads and validates the configuration under <paramref name="root"/> without following symbolic links.</summary>
    /// <param name="root">The repository root directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The file is missing, larger than 1 MiB, or not a valid configuration of version 1.</exception>
    public static async Task<BackupsConfiguration> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var document = await JsonConfigurationFile.Read(
            root, RelativePath, BackupsJsonContext.Default.BackupsDocument, cancellationToken).ConfigureAwait(false);
        return document.Problem is { } problem
            ? throw new InvalidOperationException($"{RelativePath}: $.{problem}")
            : new BackupsConfiguration(document);
    }
}
