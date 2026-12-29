using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>An entry of the catalog or of the private inventory, and how a message names it.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Index">Its position in <c>entries</c>.</param>
/// <param name="IsPrivate">Whether it is of the inventory, so that a message has only its position and nothing of its content.</param>
internal sealed record CatalogItem(BackupCatalogEntry Entry, int Index, bool IsPrivate)
{
    /// <summary>Gets the path, or <see langword="null"/> when the platform has none.</summary>
    public BackupPath? Path { get; init; }

    /// <summary>Gets the platform of the backups that hold the path, or <see langword="null"/>.</summary>
    public string? JobPlatform => BackupPlatform.OfBackup(Entry.Platform);

    /// <summary>Gets the name of a finding about the entry.</summary>
    public string Name => IsPrivate ? $"inventory {Position}" : $"{Entry.Platform}/{Entry.Name}";

    /// <summary>Gets what a finding about another entry calls it.</summary>
    public string Reference => IsPrivate ? $"{Position} of the inventory" : Entry.Name;

    /// <summary>Gets the file and the JSON path of the entry.</summary>
    public string Location => $"{(IsPrivate ? BackupCatalog.InventoryName : BackupCatalog.RelativePath)}: $.{Position}";

    private string Position => string.Create(CultureInfo.InvariantCulture, $"entries[{Index}]");
}
