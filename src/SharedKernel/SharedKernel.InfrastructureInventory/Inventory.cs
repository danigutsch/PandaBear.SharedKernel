namespace SharedKernel.InfrastructureInventory;

/// <summary>A consumer-supplied inventory.</summary>
/// <param name="Hosts">Hosts to validate and render.</param>
/// <param name="Networks">Networks that hosts can reference.</param>
/// <param name="Roles">Roles that hosts can reference.</param>
public sealed record Inventory(
    IReadOnlyList<InventoryHost> Hosts,
    IReadOnlyList<InventoryNetwork> Networks,
    IReadOnlyList<InventoryRole> Roles)
{
    /// <summary>Gets the monitoring pairs whose application responses the operator can verify.</summary>
    public IReadOnlyList<MonitoringPair> MonitoringPairs { get; init; } = [];

    /// <summary>Gets the recipient groups available to secret references.</summary>
    public IReadOnlyList<InventoryRecipientGroup> RecipientGroups { get; init; } = [];

    /// <summary>Gets the encrypted files and their declared recipient groups.</summary>
    public IReadOnlyList<InventorySecret> Secrets { get; init; } = [];

    /// <summary>Gets Ansible host variable names and the network that supplies each address.</summary>
    public IReadOnlyDictionary<string, string> AnsibleAddressVariables { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the service instances and their host placements.</summary>
    public IReadOnlyList<InventoryService> Services { get; init; } = [];

    /// <summary>Private Ansible group variable and chezmoi data documents, keyed by their consumer-relative destinations.</summary>
    public IReadOnlyDictionary<string, string> VariableDocuments { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
