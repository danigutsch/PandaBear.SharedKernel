namespace SharedKernel.Inventory.Tool;

/// <summary>One device and its state.</summary>
/// <param name="Device">The device.</param>
/// <param name="State">What is known about its firmware.</param>
internal sealed record FirmwareRow(FirmwareDevice Device, FirmwareState State);
