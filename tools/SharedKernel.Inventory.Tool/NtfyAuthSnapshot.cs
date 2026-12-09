namespace SharedKernel.Inventory.Tool;

/// <summary>What a restored ntfy auth database holds that matters to a device sign-in.</summary>
/// <param name="Users">The users by name.</param>
/// <param name="Grants">The pairs of user id and topic that carry a read grant.</param>
internal sealed record NtfyAuthSnapshot(IReadOnlyDictionary<string, NtfyAuthUser> Users, IReadOnlySet<(string UserId, string Topic)> Grants);
