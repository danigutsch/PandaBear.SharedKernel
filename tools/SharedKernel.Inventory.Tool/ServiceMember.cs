using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>A native Compose process expected to run under the selected site's default profile.</summary>
/// <param name="Name">Native Compose service name.</param>
/// <param name="Owner">Site declaration supplying the service settings.</param>
internal sealed record ServiceMember(string Name, InventoryService Owner)
{
    /// <summary>Returns the physical replica identity pinned by each standby application.</summary>
    internal static Dictionary<string, string> Replicas(IEnumerable<InventoryService> declarations) =>
        declarations.OfType<AuthentikService>().Where(identity => identity.StandbySystemIdentifier is not null)
            .ToDictionary(identity => identity.Database, identity => identity.StandbySystemIdentifier!, StringComparer.Ordinal);

    /// <summary>Expands declarations into active services. A physical standby runs its database until an explicit role switch.</summary>
    internal static IEnumerable<ServiceMember> Active(IEnumerable<InventoryService> declarations)
    {
        foreach (var service in declarations)
        {
            if (service is AuthentikService { StandbySystemIdentifier: not null })
            {
                continue;
            }

            yield return new(service.Id, service);
            if (service is AuthentikService)
            {
                yield return new(service.Id + "-worker", service);
            }
            else if (service is PaperlessService)
            {
                yield return new(service.Id + "-db", service);
                yield return new(service.Id + "-broker", service);
            }
        }
    }
}
