namespace SharedKernel.Inventory.Tool;

/// <summary>A declared reservation whose live entry differs.</summary>
/// <param name="Declared">The declared reservation.</param>
/// <param name="Differences">The differing fields.</param>
internal sealed record DhcpDrift(DhcpReservation Declared, IReadOnlyList<DhcpDifference> Differences);
