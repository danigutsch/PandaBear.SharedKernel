namespace SharedKernel.Inventory.Tool;

/// <summary>A pool the appliance has imported.</summary>
/// <param name="Name">The pool name.</param>
/// <param name="Guid">The pool GUID as an unsigned decimal number.</param>
/// <param name="Vdevs">The vdevs of the pool.</param>
internal sealed record PoolPlanLivePool(string Name, string Guid, IReadOnlyList<PoolPlanLiveVdev> Vdevs);
