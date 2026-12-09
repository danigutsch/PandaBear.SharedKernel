using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Observes the guest's independently managed bridges and the actual attachment set of a running container.</summary>
internal static class ServiceNetworkObservation
{
    /// <summary>Returns the first declared external network which cannot be verified as a local bridge.</summary>
    internal static async Task<string?> Unavailable(IEnumerable<InventoryService> services, IProcessRunner observer, CancellationToken token)
    {
        var networks = services.SelectMany(service => service.ExternalNetworks).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        foreach (var name in networks)
        {
            var result = await ServiceGuest.Read(observer, "/usr/bin/docker", ["network", "inspect", "--format", "{{.Driver}}|{{.Scope}}", name], token).ConfigureAwait(false);
            if (result.IsFailure || result.Value != "bridge|local")
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Checks that the container has the project bridge and each declared external attachment exactly once.</summary>
    internal static bool Matches(JsonElement memberships, string project, InventoryService service)
    {
        if (memberships.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        HashSet<string> expected = [project + "_aspire", .. service.ExternalNetworks];
        return memberships.EnumerateObject().All(entry => expected.Remove(entry.Name)) && expected.Count == 0;
    }
}
