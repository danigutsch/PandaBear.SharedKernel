namespace SharedKernel.Inventory.Tool;

/// <summary>The memberships of one live account that apply adds and removes so that exactly the declared groups remain.</summary>
/// <param name="Username">The login name.</param>
/// <param name="Pk">The key of the live account.</param>
/// <param name="Add">The groups to join.</param>
/// <param name="Remove">The groups to leave.</param>
internal sealed record AuthentikGroupChange(string Username, long Pk, IReadOnlyList<string> Add, IReadOnlyList<string> Remove);
