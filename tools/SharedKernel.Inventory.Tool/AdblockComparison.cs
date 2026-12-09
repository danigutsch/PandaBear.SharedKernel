namespace SharedKernel.Inventory.Tool;

/// <summary>The declared and live members of one list, split into what is missing, undeclared and matching.</summary>
/// <param name="Missing">Declared members the server lacks.</param>
/// <param name="Unmanaged">Live members that the declaration does not name.</param>
/// <param name="Matching">Members on both sides.</param>
internal sealed record AdblockComparison(IReadOnlyList<string> Missing, IReadOnlyList<string> Unmanaged, IReadOnlyList<string> Matching);
