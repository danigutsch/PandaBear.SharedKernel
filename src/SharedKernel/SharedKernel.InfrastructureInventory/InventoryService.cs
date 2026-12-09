namespace SharedKernel.InfrastructureInventory;

/// <summary>A service instance placed on a site host.</summary>
/// <param name="Id">Unique resource identifier.</param>
/// <param name="Host">Identifier of the host running the service.</param>
/// <param name="StorageRoot">Absolute Linux path dedicated to the service on its host.</param>
public abstract record InventoryService(string Id, string Host, string StorageRoot)
{
    /// <summary>Gets the existing user-defined container networks which the published service joins.</summary>
    public IReadOnlyList<string> ExternalNetworks { get; init; } = [];

    /// <summary>Gets the encrypted site values that the deployment must supply to this service.</summary>
    public virtual IReadOnlyList<ServicePassword> Credentials => [];
}
