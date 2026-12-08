using System.Net;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Resolves the typed inventory references supported inside a native variable document.</summary>
internal static class VariableReferences
{
    /// <summary>Returns the members of a declared role in ordinal host order.</summary>
    /// <exception cref="FormatException">The site does not declare the referenced role.</exception>
    internal static IEnumerable<string> Members(Inventory inventory, string role)
    {
        if (!inventory.Roles.Any(item => item.Id == role))
        {
            throw new FormatException("The variable document references an undeclared role.");
        }

        return inventory.Hosts.Where(host => host.RoleIds.Contains(role, StringComparer.Ordinal))
            .Select(static host => host.Id).Order(StringComparer.Ordinal);
    }

    /// <summary>Reads a named fact or the unique canonical network address of a declared host.</summary>
    /// <exception cref="FormatException">The host or fact is missing, or the network reference does not identify one IP address.</exception>
    internal static string HostValue(Inventory inventory, string hostId, string field, string tag)
    {
        var host = inventory.Hosts.FirstOrDefault(item => item.Id == hostId)
            ?? throw new FormatException("The variable document references an undeclared host.");
        if (tag == "!site/fact")
        {
            return host.HardwareFacts.TryGetValue(field, out var fact) ? fact
                : throw new FormatException("The variable document references an undeclared hardware fact.");
        }

        var addresses = host.Addresses.Where(item => item.NetworkId == field).Take(2).ToArray();
        if (addresses.Length != 1 || !IPAddress.TryParse(addresses[0].Value, out var address))
        {
            throw new FormatException("The address reference needs exactly one IP address on its network.");
        }

        return address.ToString();
    }
}
