namespace SharedKernel.Inventory.Tool;

/// <summary>The declared places of image references, and the repositories whose tags cannot carry an exact leading version.</summary>
/// <param name="Sources">Where the references are written.</param>
/// <param name="Exceptions">The repositories that publish no tag with an exact leading version, each with its reason.</param>
internal sealed record ImagePinsSection(IReadOnlyList<ImageSource> Sources, IReadOnlyList<ImageAllowance> Exceptions);
