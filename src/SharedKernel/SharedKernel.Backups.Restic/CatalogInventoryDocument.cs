using System.Globalization;
using System.Text;
using System.Text.Json;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>The JSON shape of the private inventory. No problem of it quotes its content.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Entries">More entries of the catalog.</param>
/// <param name="ReinstallOnly">More names that are only reinstalled.</param>
/// <param name="Installed">The IDs of the installed packages by package manager.</param>
/// <param name="Seeding">Where a new device gets its apps from.</param>
/// <param name="Factors">The names of the applications that open the vault.</param>
/// <param name="VaultTerms">The words that show that a recovery needs the vault.</param>
internal sealed record CatalogInventoryDocument(
    int Version,
    IReadOnlyList<BackupCatalogEntry>? Entries = null,
    IReadOnlyList<BackupCatalogReinstall>? ReinstallOnly = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Installed = null,
    IReadOnlyList<BackupCatalogSeeding>? Seeding = null,
    IReadOnlyList<string>? Factors = null,
    IReadOnlyList<string>? VaultTerms = null)
{
    /// <summary>Gets a sentence with the number of the compared packages, factors, and seeding rows, after a space.</summary>
    public string Comparison => string.Create(
        CultureInfo.InvariantCulture,
        $" Installed packages compared: {Installed?.Values.Sum(static ids => ids.Count) ?? 0}. Factors compared: {Factors?.Count ?? 0}. Seeding rows compared: {Seeding?.Count ?? 0}.");

    /// <summary>Reads the strict JSON of an inventory.</summary>
    /// <param name="inventory">The stream, which stays open.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The inventory is larger than 1 MiB, or is not valid JSON of this shape.</exception>
    public static async Task<CatalogInventoryDocument> Read(Stream inventory, CancellationToken cancellationToken)
    {
        var content = await BoundedReader.ReadToEnd(inventory, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"{BackupCatalog.InventoryName} is larger than 1 MiB.");
        try
        {
            return JsonConfigurationFile.Parse(content, BackupCatalog.InventoryName, BackupsJsonContext.Default.CatalogInventoryDocument);
        }
        catch (InvalidOperationException exception) when (exception.InnerException is JsonException json)
        {
            // WHY: The message of the reader has the JSON path, whose property names are content of the inventory too.
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"{BackupCatalog.InventoryName} is not valid at line {(json.LineNumber ?? 0) + 1}, byte {(json.BytePositionInLine ?? 0) + 1}. Check for a misspelled, unknown, missing, or repeated property, a value of the wrong type, or broken JSON syntax."));
        }
    }

    /// <summary>Reports whether a recovery has one of the words that show that it needs the vault, in any case and any Unicode form.</summary>
    public bool NeedsVault(string recovery) => (VaultTerms ?? []).Any(
        term => recovery.Normalize(NormalizationForm.FormC).Contains(term.Normalize(NormalizationForm.FormC), StringComparison.OrdinalIgnoreCase));

    /// <summary>Refuses texts that cannot be compared without Unicode data. The message has only their position.</summary>
    /// <param name="entries">The entries of the catalog, whose recoveries can be those of a factor.</param>
    /// <exception cref="InvalidOperationException">A path, a vault term, or the recovery of a factor is not ASCII.</exception>
    public void RequireAscii(IReadOnlyList<BackupCatalogEntry> entries)
    {
        foreach (var item in CatalogCheck.Items(Entries ?? [], isPrivate: true).Where(static item => item.Entry.Platform != BackupPlatform.Android))
        {
            UnicodeData.RequireAscii(item.Entry.Path, $"{item.Location}.path");
        }

        foreach (var (index, term) in (VaultTerms ?? []).Index())
        {
            UnicodeData.RequireAscii(term, string.Create(CultureInfo.InvariantCulture, $"{BackupCatalog.InventoryName}: $.vaultTerms[{index}]"));
        }

        foreach (var (index, factor) in (Factors ?? []).Index())
        {
            var recoveries = entries.Concat(Entries ?? []).Where(entry => entry.Name == factor).Select(static entry => entry.Recovery);
            UnicodeData.RequireAscii(
                string.Concat(recoveries), string.Create(CultureInfo.InvariantCulture, $"{BackupCatalog.InventoryName}: a recovery for $.factors[{index}]"));
        }
    }

    /// <summary>Returns the first problem, which starts with a JSON path, or <see langword="null"/>.</summary>
    /// <param name="names">The names of the catalog, which get those of the inventory.</param>
    public string? Problem(CatalogNames names)
    {
        HashSet<string> seeded = new(StringComparer.Ordinal);
        HashSet<string> sources = new(StringComparer.Ordinal);
        return Version != 1 ? "version must be 1."
            : Factors is not null && VaultTerms is not { Count: > 0 } ? "vaultTerms is required with factors."
            : Factors is { Count: 0 } ? "factors must have a name."
            : BackupCatalogDocument.NamesProblem(Entries, ReinstallOnly, names)
                ?? (Installed is null ? null : PackageManagers.Problem("installed", Installed))
                ?? BackupRules.FirstProblem("seeding", Seeding, item => item.Problem
                    ?? (!seeded.Add(item.Name) ? "name is used more than once."
                        : !sources.Add(PackageManagers.Normalize(BackupPlatform.Android, item.Source)) ? "source is used more than once."
                        : null))
                ?? BackupRules.TextsProblem("factors", Factors)
                ?? BackupRules.TextsProblem("vaultTerms", VaultTerms)
                ?? BackupRules.FirstProblem("vaultTerms", VaultTerms, static term => term.Trim() == term ? null : "must not start or end with white space.", " ");
    }
}
