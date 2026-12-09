namespace SharedKernel.Inventory.Tool;

/// <summary>A file that holds image references, with its text, so that a rewrite is made against exactly what was read.</summary>
/// <param name="Path">The repository-relative path.</param>
/// <param name="Text">The text that the references were read from.</param>
/// <param name="References">The references, in file order.</param>
internal sealed record ImageFile(string Path, string Text, IReadOnlyList<ImageReference> References);
