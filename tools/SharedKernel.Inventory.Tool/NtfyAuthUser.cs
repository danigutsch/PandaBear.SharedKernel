namespace SharedKernel.Inventory.Tool;

/// <summary>One row of a restored ntfy <c>user</c> table, without the password hash itself.</summary>
/// <param name="Id">The user id that <c>user_access</c> grants are keyed by.</param>
/// <param name="HashLength">The number of characters of the stored password hash, or zero when it is absent; the hash is never read into memory.</param>
/// <param name="Role">The role of the user, such as <c>user</c> or <c>admin</c>.</param>
/// <param name="Deleted">Whether the row is the tombstone that <c>ntfy user del</c> leaves.</param>
internal sealed record NtfyAuthUser(string Id, int HashLength, string Role, bool Deleted);
