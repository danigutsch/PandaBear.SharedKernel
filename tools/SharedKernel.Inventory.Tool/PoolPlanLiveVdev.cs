namespace SharedKernel.Inventory.Tool;

/// <summary>A vdev of an imported pool as the appliance reports it.</summary>
/// <param name="Section">The allocation class.</param>
/// <param name="Type">The vdev type.</param>
/// <param name="Devices">The whole-disk device names of the members.</param>
internal sealed record PoolPlanLiveVdev(string Section, string Type, IReadOnlyList<string> Devices);
