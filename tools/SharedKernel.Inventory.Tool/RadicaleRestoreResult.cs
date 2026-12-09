namespace SharedKernel.Inventory.Tool;

/// <summary>Collects what a walk over a restored collections tree found.</summary>
internal sealed class RadicaleRestoreResult
{
    /// <summary>Gets the reasons that the tree is not a calendar, in the order that they were found.</summary>
    internal List<string> Failures { get; } = [];

    /// <summary>Gets the collections that were found, as relative paths with forward slashes.</summary>
    internal List<string> Collections { get; } = [];

    /// <summary>Gets the UIDs of the items that are whole objects.</summary>
    internal HashSet<string> Uids { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the number of calendar and card files that were read.</summary>
    internal int Items { get; set; }
}
