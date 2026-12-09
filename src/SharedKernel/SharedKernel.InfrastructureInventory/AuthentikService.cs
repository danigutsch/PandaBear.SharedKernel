namespace SharedKernel.InfrastructureInventory;

/// <summary>An Authentik HTTP server and background worker sharing an isolated PostgreSQL database.</summary>
/// <param name="Id">Name of the server resource.</param>
/// <param name="Host">Site host running both writers.</param>
/// <param name="StorageRoot">Persistent parent of the data, template and certificate directories.</param>
/// <param name="Database">Dedicated PostgreSQL service on this host.</param>
/// <param name="Http">Published HTTP listener.</param>
/// <param name="ExternalUrl">Public-facing origin for OIDC issuer and authorization requests.</param>
/// <param name="Identity">Reviewed identity configuration and credential references.</param>
public sealed record AuthentikService(
    string Id,
    string Host,
    string StorageRoot,
    string Database,
    ServiceHttpEndpoint Http,
    Uri ExternalUrl,
    AuthentikConfiguration Identity)
    : InventoryService(Id, Host, StorageRoot)
{
    /// <inheritdoc />
    public override IReadOnlyList<ServicePassword> Credentials => [Identity.SigningKey, .. Identity.Bindings.Select(binding => binding.Password)];

    /// <summary>Gets the independently recorded PostgreSQL system identifier required to start this instance as a standby.</summary>
    public string? StandbySystemIdentifier { get; init; }
}
