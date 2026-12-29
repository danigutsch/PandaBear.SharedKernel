using SharedKernel.ConfigurationFiles;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// The catalog in <c>.config/sharedkernel-backup-catalog.json</c>: where a new machine gets each file from. <see cref="Check"/> compares it with
/// the backups that <see cref="BackupsConfiguration"/> declares. <see cref="AddInventory"/> adds what must not be in the repository. It reads no backup, and only the declared home directories, never that of the caller.
/// </summary>
public sealed class BackupCatalog
{
    /// <summary>The path of the catalog relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-backup-catalog.json";

    /// <summary>What messages call the private inventory.</summary>
    internal const string InventoryName = "inventory";

    private readonly BackupCatalogDocument _document;
    private readonly CatalogNames _names;
    private readonly CatalogInventoryDocument? _inventory;

    private BackupCatalog(BackupCatalogDocument document, CatalogNames names, CatalogInventoryDocument? inventory = null)
    {
        _document = document;
        _names = names;
        _inventory = inventory;
    }

    /// <summary>Gets the entries of the file, without those of an inventory.</summary>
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
        CatalogNames names = new();
        return document.Problem(names) is { } problem
            ? throw new InvalidOperationException($"{RelativePath}: $.{problem}")
            : new BackupCatalog(document, names);
    }

    /// <summary>
    /// Returns the catalog with a private inventory, in place of one that was added before. Findings and refusals name only positions of the
    /// inventory, never its content.
    /// </summary>
    /// <param name="inventory">The strict JSON of the inventory, which is read to its end and stays open.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The catalog with the inventory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inventory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The inventory is larger than 1 MiB, is not valid, or repeats a name or a package of the catalog.</exception>
    /// <exception cref="IOException">The inventory cannot be read.</exception>
    public async Task<BackupCatalog> AddInventory(Stream inventory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var document = await CatalogInventoryDocument.Read(inventory, cancellationToken).ConfigureAwait(false);
        CatalogNames names = new();
        _ = _document.Problem(names);
        return document.Problem(names) is { } problem
            ? throw new InvalidOperationException($"{InventoryName}: $.{problem}")
            : new BackupCatalog(_document, names, document);
    }

    /// <summary>Returns what the catalog and its inventory say about a name, as labels with values that can have any character but a control character.</summary>
    /// <param name="platform">The platform. When <c>wsl</c> has nothing with the name, the answer is that for <c>linux</c>.</param>
    /// <param name="name">The name.</param>
    /// <returns>The properties of the entry or of the reinstalled package, and where a new device gets it from, or nothing.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public IReadOnlyList<KeyValuePair<string, string>> Describe(string platform, string name)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(name);
        return new CatalogDescription(_document, _inventory).Of(platform, name);
    }

    /// <summary>Compares the catalog with the declared backups.</summary>
    /// <param name="root">The repository root, which the declarations and the exclude files are relative to.</param>
    /// <param name="configuration">The declared backups.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Every problem, or one finding that the check passed.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An exclude file cannot be used, a pattern of a backup is not supported, a path needs a home directory that is not declared, the inventory has no
    /// installed packages, or a path, a pattern, a vault term, or the recovery of a factor is not ASCII and the process has no Unicode data.
    /// </exception>
    public async Task<IReadOnlyList<BackupFinding>> Check(string root, BackupsConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(configuration);
        return await Compare(root, configuration, UnicodeData.IsAvailable, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Compares the catalog with the declared backups.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="configuration">The declared backups.</param>
    /// <param name="hasUnicodeData">Whether this process can compare texts that are not ASCII.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="InvalidOperationException">The declarations cannot be compared, as for <see cref="Check"/>.</exception>
    internal async Task<IReadOnlyList<BackupFinding>> Compare(
        string root, BackupsConfiguration configuration, bool hasUnicodeData, CancellationToken cancellationToken)
    {
        if (_inventory is { Installed: null })
        {
            // WHY: The check would pass without a comparison, although the caller piped an inventory to it.
            throw new InvalidOperationException($"{InventoryName}: $.installed is required for a check.");
        }

        var jobs = await BackupJob.Read(root, configuration, cancellationToken).ConfigureAwait(false);
        if (!hasUnicodeData)
        {
            _inventory?.RequireAscii(Entries);
            UnicodeData.RequireAscii(
            [
                .. Entries.Where(static entry => entry.Platform != BackupPlatform.Android).Select(static entry => entry.Path),
                .. configuration.Sources.SelectMany(static source => (string[])[source.Root, source.Home ?? string.Empty]),
                .. configuration.WindowsTask is { } task ? (string[])[task.Root, task.CredentialFile] : [],
                .. (configuration.Fleet?.Proofs ?? []).Select(static machine => machine.Root),
                .. jobs.SelectMany(static job => job.Excludes).Select(static exclude => exclude.Text),
            ]);
        }

        var findings = new CatalogCheck(root, _document, _inventory, _names, configuration, jobs).Problems().ToArray();
        return findings.Length > 0 ? findings : [new BackupFinding("catalog", BackupVerdict.Passed, "The catalog agrees with the declared backups." + _inventory?.Comparison)];
    }
}
