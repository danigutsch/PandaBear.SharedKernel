namespace SharedKernel.Inventory.Tool;

/// <summary>A declared vdev whose members have been matched to observed disks.</summary>
/// <param name="Section">The allocation class.</param>
/// <param name="Type">The vdev type.</param>
/// <param name="Disks">The observed disks in declaration order.</param>
internal sealed record PoolPlanPlacement(string Section, string Type, IReadOnlyList<PoolPlanDisk> Disks);
