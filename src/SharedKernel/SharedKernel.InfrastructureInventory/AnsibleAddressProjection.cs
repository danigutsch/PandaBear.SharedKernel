using System.Globalization;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Checks that each named Ansible address variable resolves to one address per host.</summary>
internal static class AnsibleAddressProjection
{
    /// <summary>Checks variable names and their network references.</summary>
    internal static void Validate(Inventory inventory, ValidationErrors errors)
    {
        foreach (var (name, networkId) in inventory.AnsibleAddressVariables)
        {
            if (string.IsNullOrEmpty(name) || char.IsAsciiDigit(name[0]) || !name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_'))
            {
                Report(errors, "ansibleAddressVariables", "Expected an Ansible variable name containing ASCII letters, digits or underscores, starting with a letter or underscore.");
            }

            ValidateNetwork(inventory, networkId, "ansibleAddressVariables", errors);
        }
    }

    /// <summary>Checks that a declared network supplies exactly one address for each host.</summary>
    internal static void ValidateNetwork(Inventory inventory, string networkId, string field, ValidationErrors errors)
    {
        if (!inventory.Networks.Any(network => StringComparer.Ordinal.Equals(network.Id, networkId)))
        {
            Report(errors, field, "The network supplying an Ansible address is undeclared.");
            return;
        }

        for (var index = 0; index < inventory.Hosts.Count; index++)
        {
            var addresses = inventory.Hosts[index].Addresses;
            if (addresses.Count(address => StringComparer.Ordinal.Equals(address.NetworkId, networkId)) != 1)
            {
                var location = string.Create(CultureInfo.InvariantCulture, $"hosts[{index}].addresses");
                Report(errors, location, "Each host needs exactly one address on the projected network.");
            }
        }
    }

    private static void Report(ValidationErrors errors, string field, string message)
        => errors.Add(Result.Invalid(detail: message, field: field, message: message));
}
