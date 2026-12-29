namespace SharedKernel.Backups.Restic;

/// <summary>The JSON shape of <c>.config/sharedkernel-backup-catalog.json</c>.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Entries">What a new machine needs.</param>
/// <param name="Exclusions">What the backups leave out.</param>
/// <param name="ReinstallOnly">The names whose packages have no settings to recover.</param>
internal sealed record BackupCatalogDocument(
    int Version,
    IReadOnlyList<BackupCatalogEntry> Entries,
    IReadOnlyList<BackupCatalogExclusion>? Exclusions = null,
    IReadOnlyList<BackupCatalogReinstall>? ReinstallOnly = null)
{
    /// <summary>Returns the first problem of the entries and of the names that are only reinstalled, or <see langword="null"/>.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="reinstalls">The names that are only reinstalled.</param>
    /// <param name="names">The names so far, which get the new ones.</param>
    public static string? NamesProblem(IReadOnlyList<BackupCatalogEntry>? entries, IReadOnlyList<BackupCatalogReinstall>? reinstalls, CatalogNames names) =>
        BackupRules.FirstProblem("entries", entries, entry => entry.Problem ?? names.Add(entry.Name, [entry.Platform], entry.Packages, entry.AbsentOn?.Keys))
            ?? BackupRules.FirstProblem("reinstallOnly", reinstalls, item => item.Problem ?? names.Add(item.Name, [.. item.Targets], item.Packages));

    /// <summary>Returns the first problem of the document, which starts with a JSON path, or <see langword="null"/>.</summary>
    /// <param name="names">Gets the names of the document.</param>
    public string? Problem(CatalogNames names)
    {
        HashSet<(string Platform, string Pattern)> patterns = [];
        return Version != 1
            ? "version must be 1."
            : NamesProblem(Entries, ReinstallOnly, names)
                ?? BackupRules.FirstProblem(
                    "exclusions", Exclusions, item => item.Problem ?? (patterns.Add((item.Platform, item.Pattern)) ? null : "pattern is used more than once for the platform."));
    }
}
