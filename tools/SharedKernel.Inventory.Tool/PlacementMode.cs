namespace SharedKernel.Inventory.Tool;

/// <summary>Which future the site is in: whether memory still decides the two gates that read it.</summary>
internal enum PlacementMode
{
    /// <summary>Memory is scarce, so the transcode and household gates answer the general host.</summary>
    Constrained,

    /// <summary>Memory no longer forbids it, so the transcode and household gates answer the storage host.</summary>
    Unconstrained,
}
