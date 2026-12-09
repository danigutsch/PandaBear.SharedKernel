namespace SharedKernel.Inventory.Tool;

/// <summary>One disk as the appliance reports it.</summary>
/// <param name="Id">The stable identifier of the disk.</param>
/// <param name="Device">The whole-disk device name.</param>
/// <param name="Serial">The serial number.</param>
/// <param name="Model">The model, when reported.</param>
/// <param name="Subsystem">The subsystem, when reported.</param>
/// <param name="System">Whether the disk holds the appliance's own system or boot data.</param>
/// <param name="Pool">The pool the disk belongs to or carries a label of, or <see langword="null"/> when it is blank.</param>
internal sealed record PoolPlanDisk(string Id, string Device, string Serial, string? Model, string? Subsystem, bool System, string? Pool);
