namespace SharedKernel.Inventory.Tool;

/// <summary>One field whose live value differs from the declared value.</summary>
/// <param name="Field">Declaration field name.</param>
/// <param name="Actual">The value the server holds.</param>
/// <param name="Expected">The declared value.</param>
internal sealed record DhcpDifference(string Field, string Actual, string Expected);
