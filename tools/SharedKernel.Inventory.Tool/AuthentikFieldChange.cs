namespace SharedKernel.Inventory.Tool;

/// <summary>The fields of one live account that apply sets back to the declared values.</summary>
/// <param name="Username">The login name.</param>
/// <param name="Pk">The key of the live account.</param>
/// <param name="Differences">The differing fields.</param>
internal sealed record AuthentikFieldChange(string Username, long Pk, IReadOnlyList<AuthentikFieldDifference> Differences);
