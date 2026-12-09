namespace SharedKernel.Inventory.Tool;

/// <summary>One managed field of a live account that differs from the declaration.</summary>
/// <param name="Field">The Authentik field: <c>name</c>, <c>email</c> or <c>is_active</c>.</param>
/// <param name="Actual">The live value.</param>
/// <param name="Expected">The declared value.</param>
internal sealed record AuthentikFieldDifference(string Field, string Actual, string Expected);
