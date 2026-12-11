namespace SharedKernel.Inventory.Tool;

/// <summary>A plain decimal scalar of a roster, such as a coordinate, kept as it was spelled and written without quotes.</summary>
/// <param name="Text">The spelling.</param>
internal sealed record PlainNumber(string Text);
