namespace SharedKernel.Inventory.Tool;

/// <summary>The sops stores that a search found, and what it could not look at.</summary>
/// <param name="Files">The relative paths of the stores, with <c>/</c> separators, in ordinal order.</param>
/// <param name="Problems">One line for each root or entry that could not be searched or judged, so that silence never reads as an empty directory.</param>
internal sealed record SecretsFileSet(IReadOnlyList<string> Files, IReadOnlyList<string> Problems);
