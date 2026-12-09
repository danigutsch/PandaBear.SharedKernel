namespace SharedKernel.Inventory.Tool;

/// <summary>The facts of one service as declared: the checked facts, or the reason that they cannot be used.</summary>
/// <param name="Service">The service name.</param>
/// <param name="Facts">The facts, or <see langword="null"/> when the row was refused.</param>
/// <param name="Refusal">Why the row was refused, or <see langword="null"/> when it was read.</param>
internal sealed record PlacementFactsRow(string Service, PlacementFacts? Facts, string? Refusal);
