using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Checks the model independently of its source format.</summary>
public static class InventoryValidator
{
    /// <summary>Validates the inventory and returns any field-level errors.</summary>
    /// <param name="inventory">The inventory to validate.</param>
    /// <returns>The result of validation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inventory"/> is <see langword="null"/>.</exception>
    public static Result Validate(Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var errors = new ValidationErrors();
        var networks = Index(inventory.Networks, static network => network.Id, "networks", errors);
        var roles = Index(inventory.Roles, static role => role.Id, "roles", errors);
        var hosts = Index(inventory.Hosts, static host => host.Id, "hosts", errors);
        _ = Index(inventory.MonitoringPairs, static pair => pair.Id, "monitoringPairs", errors);
        foreach (var pair in inventory.MonitoringPairs)
        {
            MonitoringPairValidation.Validate(pair, errors);
        }

        ServiceValidation.Validate(inventory, hosts, errors);
        ValidateSecrets(inventory, errors);
        ValidateRoleDefinitions(inventory.Roles, errors);
        AnsibleAddressProjection.Validate(inventory, errors);

        var addresses = new HashSet<(int Network, IPAddress Address)>();
        for (var index = 0; index < inventory.Hosts.Count; index++)
        {
            var host = inventory.Hosts[index];
            var location = At("hosts", index);
            ManagementValidation.Validate(host, location, inventory.Services, errors);
            ValidateHostRoles(host, location, inventory.Roles, roles, errors);
            ValidateAddresses(host.Addresses, location, networks, addresses, errors);
        }

        return errors.HasErrors ? errors.ToResult() : Result.Ok();
    }

    private static Dictionary<string, int> Index<T>(
        IReadOnlyList<T> items, Func<T, string> getId, string collection, ValidationErrors errors)
    {
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var position = 0; position < items.Count; position++)
        {
            var id = getId(items[position]);
            if (string.IsNullOrWhiteSpace(id))
            {
                Report(errors, At(collection, position) + ".id", "An identifier is required.");
            }
            else if (!index.TryAdd(id, position))
            {
                Report(errors, At(collection, position) + ".id", "The identifier is already declared in this collection.");
            }
        }

        return index;
    }

    private static void ValidateSecrets(Inventory inventory, ValidationErrors errors)
    {
        var groups = Index(inventory.RecipientGroups, static group => group.Id, "recipientGroups", errors);
        for (var index = 0; index < inventory.RecipientGroups.Count; index++)
        {
            errors.AddIfFailed(inventory.RecipientGroups[index].ExpectedRecipients(At("recipientGroups", index)));
        }

        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < inventory.Secrets.Count; index++)
        {
            var secret = inventory.Secrets[index];
            var location = At("secrets", index);
            var path = EncryptedFilePath.Create(secret.Path, location + ".path");
            if (!path.TryGetValue(out var file) || file.Format is null)
            {
                errors.Add(location + ".path", "Supply a relative SOPS YAML or JSON file path.");
            }
            else if (!paths.Add(file.Value))
            {
                errors.Add(location + ".path", "The encrypted file is already declared.");
            }

            if (string.IsNullOrWhiteSpace(secret.RecipientGroup) || !groups.ContainsKey(secret.RecipientGroup))
            {
                errors.Add(location + ".recipientGroup", "The recipient group is undeclared.");
            }
        }
    }

    private static void ValidateRoleDefinitions(IReadOnlyList<InventoryRole> roles, ValidationErrors errors)
    {
        for (var role = 0; role < roles.Count; role++)
        {
            var facts = roles[role].RequiredHardwareFacts;
            for (var fact = 0; fact < facts.Count; fact++)
            {
                if (string.IsNullOrWhiteSpace(facts[fact]))
                {
                    Report(errors, At(At("roles", role) + ".requiredHardwareFacts", fact), "A hardware fact name is required.");
                }
            }
        }
    }

    private static void ValidateHostRoles(
        InventoryHost host, string location, IReadOnlyList<InventoryRole> roles, Dictionary<string, int> roleIndex, ValidationErrors errors)
    {
        for (var index = 0; index < host.RoleIds.Count; index++)
        {
            var id = host.RoleIds[index];
            if (string.IsNullOrWhiteSpace(id) || !roleIndex.TryGetValue(id, out var role))
            {
                Report(errors, At(location + ".roles", index), "The referenced role is undeclared.");
                continue;
            }

            ValidateHardwareFacts(host.HardwareFacts, location, roles[role].RequiredHardwareFacts, role, errors);
        }
    }

    private static void ValidateHardwareFacts(
        IReadOnlyDictionary<string, string> hardwareFacts, string location, IReadOnlyList<string> requirements, int role, ValidationErrors errors)
    {
        for (var fact = 0; fact < requirements.Count; fact++)
        {
            var name = requirements[fact];
            if (!string.IsNullOrWhiteSpace(name)
                && (!hardwareFacts.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value)))
            {
                var declaration = At(At("roles", role) + ".requiredHardwareFacts", fact);
                Report(errors, location + ".hardwareFacts", "A hardware fact required by " + declaration + " is missing.");
            }
        }
    }

    private static void ValidateAddresses(
        IReadOnlyList<InventoryAddress> addresses,
        string location,
        Dictionary<string, int> networks,
        HashSet<(int Network, IPAddress Address)> assigned,
        ValidationErrors errors)
    {
        for (var index = 0; index < addresses.Count; index++)
        {
            var address = addresses[index];
            var field = At(location + ".addresses", index);
            var network = -1;
            if (string.IsNullOrWhiteSpace(address.NetworkId) || !networks.TryGetValue(address.NetworkId, out network))
            {
                Report(errors, field + ".network", "The referenced network is undeclared.");
                network = -1;
            }

            if (!TryParseAddress(address.Value, out var ip))
            {
                Report(errors, field + ".value", "Supply a dotted-decimal IPv4 address or a bare IPv6 address without a scope.");
                continue;
            }

            var canonical = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
            if (network >= 0 && !assigned.Add((network, canonical)))
            {
                Report(errors, field + ".value", "The IP address is already assigned on this network.");
            }
        }
    }

    private static bool TryParseAddress(string value, [NotNullWhen(true)] out IPAddress? address)
    {
        // WHY: IPAddress also accepts integer and octal IPv4, plus IPv6 endpoints with a port.
        return IPAddress.TryParse(value, out address)
            && !value.AsSpan().ContainsAny('[', '%')
            && (address.AddressFamily != AddressFamily.InterNetwork || address.ToString().Equals(value, StringComparison.Ordinal));
    }

    private static string At(string field, int index) => string.Create(CultureInfo.InvariantCulture, $"{field}[{index}]");

    private static void Report(ValidationErrors errors, string field, string message) =>
        errors.Add(Result.Invalid(detail: message, field: field, message: message));
}
