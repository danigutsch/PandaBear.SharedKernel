using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Maps the supported YAML document version into the source-independent inventory.</summary>
internal static class InventorySchema
{
    /// <summary>Requires all version 1 fields and projects them into the inventory model.</summary>
    /// <exception cref="FormatException">The document does not conform to the supported schema.</exception>
    internal static Inventory Read(JsonNode root)
    {
        if (root is not JsonObject fields)
        {
            throw new FormatException("Expected a mapping for the site.");
        }

        var groups = OptionalSequence(fields, "recipientGroups", ReadRecipientGroup);
        var secrets = OptionalSequence(fields, "secrets", ReadSecret);
        var projectedAddresses = fields.Remove("ansibleAddressVariables", out var variables)
            ? TextMap(variables, "ansibleAddressVariables") : new Dictionary<string, string>(StringComparer.Ordinal);
        var documents = fields.Remove("variableDocuments", out var templates)
            ? TextMap(templates, "variableDocuments") : new Dictionary<string, string>(StringComparer.Ordinal);
        var site = Fields(fields, "site", "schemaVersion", "networks", "roles", "hosts");
        if (Text(site["schemaVersion"], "schemaVersion") != "1")
        {
            throw new FormatException("Unsupported inventory schemaVersion. Expected 1.");
        }

        return new Inventory(
            Sequence(site, "hosts", ReadHost),
            Sequence(site, "networks", ReadNetwork),
            Sequence(site, "roles", ReadRole))
        {
            RecipientGroups = groups,
            Secrets = secrets,
            VariableDocuments = documents,
            AnsibleAddressVariables = projectedAddresses
        };
    }

    private static InventoryNetwork ReadNetwork(JsonNode? node)
    {
        var network = Fields(node, "network", "id");
        return new InventoryNetwork(Text(network["id"], "network id"));
    }

    private static InventoryRole ReadRole(JsonNode? node)
    {
        var role = Fields(node, "role", "id", "requiredHardwareFacts");
        return new InventoryRole(Text(role["id"], "role id"), Sequence(role, "requiredHardwareFacts", fact => Text(fact, "requiredHardwareFacts")));
    }

    private static InventoryHost ReadHost(JsonNode? node)
    {
        var host = Fields(node, "host", "id", "roles", "addresses", "hardwareFacts");
        return new InventoryHost(
            Text(host["id"], "host id"),
            Sequence(host, "roles", role => Text(role, "host role")),
            Sequence(host, "addresses", ReadAddress),
            TextMap(host["hardwareFacts"], "hardwareFacts"));
    }

    private static InventoryAddress ReadAddress(JsonNode? node)
    {
        var address = Fields(node, "address", "network", "value");
        return new InventoryAddress(Text(address["network"], "address network"), Text(address["value"], "address value"));
    }

    private static InventoryRecipientGroup ReadRecipientGroup(JsonNode? node)
    {
        var group = Fields(node, "recipient group", "id", "shared", "admins", "owners");
        var shared = Text(group["shared"], "shared") switch
        {
            "true" => true,
            "false" => false,
            _ => throw new FormatException("The shared field requires true or false.")
        };
        return new InventoryRecipientGroup(
            Text(group["id"], "recipient group id"), shared,
            Sequence(group, "admins", recipient => Text(recipient, "admin recipient")),
            Sequence(group, "owners", recipient => Text(recipient, "owner recipient")));
    }

    private static InventorySecret ReadSecret(JsonNode? node)
    {
        var reference = Fields(node, "secret reference", "path", "recipientGroup");
        return new InventorySecret(Text(reference["path"], "secret path"), Text(reference["recipientGroup"], "recipientGroup"));
    }

    private static Dictionary<string, string> TextMap(JsonNode? node, string field)
        => node is JsonObject pairs
            ? pairs.ToDictionary(pair => pair.Key, pair => Text(pair.Value, field), StringComparer.Ordinal)
            : throw new FormatException($"Expected a mapping for {field}.");

    private static T[] OptionalSequence<T>(JsonObject mapping, string name, Func<JsonNode?, T> read)
    {
        if (!mapping.ContainsKey(name))
        {
            return [];
        }

        var items = Sequence(mapping, name, read);
        mapping.Remove(name);
        return items;
    }

    private static JsonObject Fields(JsonNode? node, string location, params ReadOnlySpan<string> names)
    {
        if (node is not JsonObject mapping)
        {
            throw new FormatException($"Expected a mapping for {location}.");
        }

        foreach (var name in names)
        {
            if (!mapping.ContainsKey(name))
            {
                throw new FormatException($"The {location} mapping requires the {name} field.");
            }
        }

        if (mapping.Count != names.Length)
        {
            throw new FormatException($"Unknown field in the {location} mapping.");
        }

        return mapping;
    }

    private static T[] Sequence<T>(JsonObject mapping, string name, Func<JsonNode?, T> read)
        => mapping[name] is JsonArray values
            ? values.Select(read).ToArray()
            : throw new FormatException($"Expected a sequence for {name}.");

    private static string Text(JsonNode? node, string field)
        => node is JsonValue scalar && scalar.TryGetValue<string>(out var value)
            ? value
            : throw new FormatException($"Expected scalar text for {field}.");
}
