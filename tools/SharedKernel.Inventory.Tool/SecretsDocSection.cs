namespace SharedKernel.Inventory.Tool;

/// <summary>The <c>document</c> section: a registry of names and metadata, the document that shows it, and the layout of the block between two marker lines.</summary>
/// <param name="Registry">The relative path of the registry file.</param>
/// <param name="Target">The relative path of the document that holds the block.</param>
/// <param name="Begin">The exact marker line that opens the block, and the first line of the rendering.</param>
/// <param name="End">The exact marker line that closes the block, and the last line of the rendering.</param>
/// <param name="Preamble">Lines that open the block, or an empty list.</param>
/// <param name="Empty">The text of a flags cell that carries no flag.</param>
/// <param name="Tables">The tables, in order.</param>
internal sealed record SecretsDocSection(string Registry, string Target, string Begin, string End, IReadOnlyList<string> Preamble, string Empty, IReadOnlyList<SecretsDocTable> Tables);
