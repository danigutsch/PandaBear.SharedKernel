namespace SharedKernel.Inventory.Tool;

/// <summary>What converging the declared items needs.</summary>
/// <param name="Changes">One entry per declared item, in declaration order.</param>
/// <param name="Undeclared">The names of items in the collection that the declaration does not mention. They are reported and never touched.</param>
internal sealed record VaultwardenPlan(IReadOnlyList<VaultwardenChange> Changes, IReadOnlyList<string> Undeclared)
{
    /// <summary>Gets a value indicating whether every item already matches.</summary>
    internal bool IsEmpty => Changes.All(static change => change.Action == VaultwardenAction.Unchanged);

    /// <summary>Overwrites the keys of every item that the plan decrypted. Items that matched no declared name were never kept.</summary>
    internal void Wipe()
    {
        foreach (var change in Changes)
        {
            change.Live?.Wipe();
        }
    }
}
