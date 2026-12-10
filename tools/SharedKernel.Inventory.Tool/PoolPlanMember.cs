namespace SharedKernel.Inventory.Tool;

/// <summary>A disk that a declared vdev names, with the facts the disk must show before anything is written to it.</summary>
/// <param name="Id">The stable identifier of the disk.</param>
/// <param name="Serial">The serial number the disk must report.</param>
/// <param name="Model">The model the disk must report, when declared.</param>
/// <param name="Device">The device name the disk must currently have, when declared.</param>
/// <param name="Subsystem">The subsystem the disk must report, when declared.</param>
internal sealed record PoolPlanMember(string Id, string Serial, string? Model, string? Device, string? Subsystem);
