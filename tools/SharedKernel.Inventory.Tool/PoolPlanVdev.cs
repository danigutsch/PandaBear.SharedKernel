namespace SharedKernel.Inventory.Tool;

/// <summary>A declared vdev of one allocation class.</summary>
/// <param name="Section">The allocation class: <c>data</c>, <c>cache</c>, <c>log</c>, <c>special</c> or <c>dedup</c>.</param>
/// <param name="Type">The vdev type.</param>
/// <param name="Members">The disks of the vdev in declaration order.</param>
internal sealed record PoolPlanVdev(string Section, string Type, IReadOnlyList<PoolPlanMember> Members);
