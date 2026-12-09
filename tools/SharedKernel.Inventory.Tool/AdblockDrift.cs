namespace SharedKernel.Inventory.Tool;

/// <summary>One named difference between the declaration and the server.</summary>
/// <param name="Kind">Stable machine-readable kind.</param>
/// <param name="Values">The differing names or values, already safe to print.</param>
internal sealed record AdblockDrift(string Kind, IReadOnlyList<string> Values);
