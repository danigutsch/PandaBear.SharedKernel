namespace SharedKernel.Inventory.Tool;

/// <summary>One declared person: the Authentik account and exactly the groups it holds.</summary>
/// <param name="Username">The login name.</param>
/// <param name="DisplayName">The display name that Authentik shows.</param>
/// <param name="Email">The address of the account.</param>
/// <param name="Groups">The names of the groups the person belongs to, in order and without repeats.</param>
internal sealed record AuthentikPerson(string Username, string DisplayName, string Email, IReadOnlyList<string> Groups);
