namespace SharedKernel.Inventory.Tool;

/// <summary>The declared pool and everything the appliance reported about it.</summary>
/// <param name="Name">The declared pool name.</param>
/// <param name="Guid">The declared pool GUID, or <see langword="null"/> when the pool has no known identity yet.</param>
/// <param name="Recreate">Whether a missing pool with a declared GUID may be created again.</param>
/// <param name="Vdevs">The declared vdevs.</param>
/// <param name="Disks">Every observed disk.</param>
/// <param name="Live">Every imported pool.</param>
/// <param name="Importable">Every pool that could be imported.</param>
internal sealed record PoolPlanInput(
    string Name,
    string? Guid,
    bool Recreate,
    IReadOnlyList<PoolPlanVdev> Vdevs,
    IReadOnlyList<PoolPlanDisk> Disks,
    IReadOnlyList<PoolPlanLivePool> Live,
    IReadOnlyList<PoolPlanImportable> Importable);
