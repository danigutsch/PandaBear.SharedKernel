namespace SharedKernel.Inventory.Tool;

/// <summary>What a walk of an import source found.</summary>
/// <param name="Files">The media files, in path order.</param>
/// <param name="NotMedia">How many files the server does not accept by type.</param>
/// <param name="Links">How many links were left alone rather than followed out of the tree.</param>
/// <param name="Oversized">Files larger than the declared limit; any makes the whole run refuse.</param>
internal sealed record ImmichSourceScan(IReadOnlyList<ImmichSourceFile> Files, int NotMedia, int Links, IReadOnlyList<string> Oversized);
