namespace SharedKernel.Inventory.Tool;

/// <summary>A pool that sits on disks but is not imported.</summary>
/// <param name="Name">The pool name.</param>
/// <param name="Guid">The pool GUID as an unsigned decimal number.</param>
/// <param name="Devices">The whole-disk device names that make up the pool.</param>
internal sealed record PoolPlanImportable(string Name, string Guid, IReadOnlyList<string> Devices);
