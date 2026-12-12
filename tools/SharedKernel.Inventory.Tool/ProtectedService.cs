namespace SharedKernel.Inventory.Tool;

/// <summary>What a protected session needs to know of one service: how its declaration is read, how its API token is accepted, how long a session may take and how its client is opened.</summary>
/// <typeparam name="TSite">The service's declaration.</typeparam>
/// <typeparam name="TApi">The service's client.</typeparam>
/// <param name="Name">The service's name in diagnostics, such as <c>Forgejo</c>.</param>
/// <param name="Read">Reads and validates the declaration.</param>
/// <param name="AcceptToken">Returns the token to send, trimmed, or <see langword="null"/> when the value read is missing or malformed.</param>
/// <param name="TokenRefused">The diagnostic for a token that <paramref name="AcceptToken"/> refuses.</param>
/// <param name="Timeout">How long the whole session may take, or <see cref="Timeout.InfiniteTimeSpan"/> when its commands bound their own requests.</param>
/// <param name="Open">Opens the client on a transport for a declaration and the accepted token, or <see langword="null"/> for a session without one.</param>
/// <param name="Check">What the operator should check when the service did not confirm, such as <c>the token, its scope and the server</c>.</param>
internal sealed record ProtectedService<TSite, TApi>(
    string Name,
    Func<string, CancellationToken, Task<TSite>> Read,
    Func<string?, string?> AcceptToken,
    string TokenRefused,
    TimeSpan Timeout,
    Func<HttpClient, TSite, string?, TApi> Open,
    string Check);
