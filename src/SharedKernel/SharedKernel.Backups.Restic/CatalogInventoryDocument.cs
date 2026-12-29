using System.Globalization;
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

    /// <summary>Returns the first problem, which starts with a JSON path, or <see langword="null"/>.</summary>
    /// <param name="names">The names of the catalog, which get those of the inventory.</param>
    public string? Problem(CatalogNames names)
    {
        HashSet<string> seeded = new(StringComparer.Ordinal);
        return Version != 1 ? "version must be 1."
            : Factors is not null && VaultTerms is not { Count: > 0 } ? "vaultTerms is required with factors."
            : BackupCatalogDocument.NamesProblem(Entries, ReinstallOnly, names)
                ?? (Installed is null ? null : PackageManagers.Problem("installed", Installed))
                ?? BackupRules.FirstProblem("seeding", Seeding, item => item.Problem ?? (seeded.Add(item.Name) ? null : "name is used more than once."))
                ?? BackupRules.TextsProblem("factors", Factors)
                ?? BackupRules.TextsProblem("vaultTerms", VaultTerms);
    }
}
