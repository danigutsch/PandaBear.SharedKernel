namespace SharedKernel.InfrastructureInventory;

/// <summary>Places an authenticated, append-only restic REST backend on a site host.</summary>
/// <param name="Id">Unique service identifier.</param>
/// <param name="Host">Site host identifier.</param>
/// <param name="StorageRoot">Persistent root for all private repository namespaces.</param>
/// <param name="Accounts">Accounts allowed to access their own repository namespaces.</param>
public sealed record RestServerService(string Id, string Host, string StorageRoot, IReadOnlyList<RestServerAccount> Accounts)
    : InventoryService(Id, Host, StorageRoot)
{
    /// <inheritdoc />
    public override IReadOnlyList<ServicePassword> Credentials => [.. Accounts.OrderBy(account => account.Username, StringComparer.Ordinal).Select(account => account.Hash)];

    /// <summary>Gets the optional host listener. Without it, the service is only reachable on the Compose network.</summary>
    public ServiceHttpEndpoint? Http { get; init; }
}
