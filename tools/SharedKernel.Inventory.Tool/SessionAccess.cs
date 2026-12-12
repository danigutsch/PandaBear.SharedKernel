namespace SharedKernel.Inventory.Tool;

/// <summary>Which declared account a command acts as, and the check that the account has exactly the privilege the command needs.</summary>
/// <typeparam name="TSite">The service's declaration.</typeparam>
/// <typeparam name="TApi">The service's client.</typeparam>
/// <param name="Credential">Chooses the account from the declaration, or returns <see langword="null"/> when the declaration has none for the command.</param>
/// <param name="Refusal">Returns why the declared account may not run the command against the declaration, or <see langword="null"/> when it may.</param>
internal sealed record SessionAccess<TSite, TApi>(Func<TSite, AccountCredential?> Credential, Func<TApi, TSite, string, CancellationToken, Task<string?>> Refusal);
