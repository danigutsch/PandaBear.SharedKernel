namespace SharedKernel.Backups.Restic;

/// <summary>What a catalog and its private inventory say about one name.</summary>
/// <param name="catalog">The catalog.</param>
/// <param name="inventory">The inventory, or <see langword="null"/>.</param>
internal sealed class CatalogDescription(BackupCatalogDocument catalog, CatalogInventoryDocument? inventory)
{
    /// <summary>Returns the labels and values of a name, or nothing.</summary>
    /// <param name="platform">The platform. When <c>wsl</c> has nothing with the name, the answer is that for <c>linux</c>.</param>
    /// <param name="name">The name.</param>
    public IReadOnlyList<KeyValuePair<string, string>> Of(string platform, string name)
    {
        var properties = catalog.Entries.Concat(inventory?.Entries ?? []).FirstOrDefault(entry => entry.Platform == platform && entry.Name == name) is { } entry
            ? EntryProperties(entry)
            : (catalog.ReinstallOnly ?? []).Concat(inventory?.ReinstallOnly ?? []).FirstOrDefault(item => item.Name == name && item.Targets.Contains(platform)) is { } item
                ? ReinstallProperties(platform, item)
                : null;
        if (properties is null)
        {
            return platform == BackupPlatform.Wsl ? Of(BackupPlatform.Linux, name) : [];
        }

        var seeding = inventory?.Seeding?.FirstOrDefault(row => row.Name == name);
        (string Label, string? Value)[] all = [.. properties, ("seeding.source", seeding?.Source), ("seeding.method", seeding?.Method), ("seeding.note", seeding?.Note)];
        return [.. all.Where(static property => property.Value is not null).Select(static property => KeyValuePair.Create(property.Label, property.Value!))];
    }

    private static IEnumerable<(string Label, string? Value)> EntryProperties(BackupCatalogEntry entry) =>
    [
        ("name", entry.Name),
        ("platform", entry.Platform),
        ("path", entry.Path),
        ("source", entry.Source),
        ("recovery", entry.Recovery),
        ("declaration", entry.Declaration),
        ("check", entry.Check),
        .. PackageProperties(entry.Platform, entry.Packages),
        .. (entry.AbsentOn ?? new Dictionary<string, string>()).OrderBy(static reason => reason.Key, StringComparer.Ordinal).Select(static reason => ($"absentOn.{reason.Key}", (string?)reason.Value)),
    ];

    private static IEnumerable<(string Label, string? Value)> ReinstallProperties(string platform, BackupCatalogReinstall item) =>
    [
        ("name", item.Name),
        ("platform", platform),
        ("recovery", "Reinstall the package. It has no settings to recover."),
        .. PackageProperties(platform, item.Packages),
    ];

    private static IEnumerable<(string Label, string? Value)> PackageProperties(string platform, IReadOnlyDictionary<string, IReadOnlyList<string>>? packages) =>
        (packages ?? new Dictionary<string, IReadOnlyList<string>>())
            .Where(manager => PackageManagers.Reaches(manager.Key, platform))
            .OrderBy(static manager => manager.Key, StringComparer.Ordinal)
            .Select(static manager => ($"packages.{manager.Key}", (string?)string.Join(", ", manager.Value)));
}
