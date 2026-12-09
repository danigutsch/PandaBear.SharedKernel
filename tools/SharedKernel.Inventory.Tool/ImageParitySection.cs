namespace SharedKernel.Inventory.Tool;

/// <summary>The declared stacks that the parity contract is checked for.</summary>
/// <param name="ComposeRoot">The repository-relative directory whose subdirectories are the stacks.</param>
/// <param name="DataRootVariable">The name of the variable that holds the portable data root, written <c>${NAME}</c> in a mount.</param>
/// <param name="Catalog">Where and how a catalog declares each counterpart's PostgreSQL major, or <see langword="null"/>.</param>
/// <param name="ConfigOnly">The directories that hold configuration and no stack, each with its reason.</param>
internal sealed record ImageParitySection(string ComposeRoot, string DataRootVariable, ImageCatalog? Catalog, IReadOnlyList<ImageAllowance> ConfigOnly);
