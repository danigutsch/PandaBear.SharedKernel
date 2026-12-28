using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>The JSON shape of <c>.config/sharedkernel-backup-catalog.json</c>.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Entries">What a new machine needs.</param>
/// <param name="Exclusions">What the backups leave out.</param>
internal sealed record BackupCatalogDocument(
    int Version, IReadOnlyList<BackupCatalogEntry> Entries, IReadOnlyList<BackupCatalogExclusion>? Exclusions = null)
{
    /// <summary>Gets the first problem of the document, which starts with a JSON path, or <see langword="null"/>.</summary>
    public string? Problem => Version != 1
        ? "version must be 1."
        : First("entries", Entries, static entry => entry.Problem, static entry => (entry.Platform, entry.Name), "name is used more than once for the platform.")
            ?? First("exclusions", Exclusions ?? [], static exclusion => exclusion.Problem, static exclusion => (exclusion.Platform, exclusion.Pattern), "pattern is used more than once for the platform.");

    private static string? First<T>(
        string section, IReadOnlyList<T> items, Func<T, string?> problemOf, Func<T, (string Platform, string Key)> keyOf, string repeated)
        where T : class
    {
        HashSet<(string Platform, string Key)> keys = [];
        for (var index = 0; index < items.Count; index++)
        {
            // WHY: JSON can hold null entries in spite of the type.
            var problem = (T?)items[index] is { } item
                ? problemOf(item) ?? (keys.Add(keyOf(item)) ? null : repeated)
                : "value must be an object.";
            if (problem is not null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{section}[{index}].{problem}");
            }
        }

        return null;
    }
}
