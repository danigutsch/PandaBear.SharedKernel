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
        var services = OptionalSequence(fields, "services", ReadService);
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
            Services = services,
            VariableDocuments = documents,
            AnsibleAddressVariables = projectedAddresses
        };
    }

    private static InventoryService ReadService(JsonNode? node)
    {
        if (node is not JsonObject service)
        {
            throw new FormatException("Expected a mapping for each service.");
        }

        string Field(string name) => Text(service[name], name);
        var type = Field("type");
        if (type == "postgres")
        {
            Fields(service, "PostgreSQL service", "id", "type", "host", "storageRoot", "databaseName", "passwordParameter", "passwordSecret");
            return new PostgresService(Field("id"), Field("host"), Field("storageRoot"), Field("databaseName"), Field("passwordParameter"), Field("passwordSecret"));
        }

        if (type == "forgejo")
        {
            ForgejoBackupPolicy? backup = null;
            if (service.Remove("backup", out var backupField))
            {
                var policy = Fields(backupField, "backup", "recipientGroup", "repository", "path", "tokenSecret");
                backup = new ForgejoBackupPolicy(Text(policy["recipientGroup"], "recipientGroup"), Text(policy["repository"], "repository"),
                    Text(policy["path"], "path"), Text(policy["tokenSecret"], "tokenSecret"));
            }

            ServiceSshEndpoint? ssh = null;
            if (service.Remove("ssh", out var sshField))
            {
                var endpoint = Fields(sshField, "ssh", "network", "host", "port");
                ssh = new ServiceSshEndpoint(Text(endpoint["network"], "network"), Text(endpoint["host"], "host"), Port(endpoint, "port"));
            }

            Uri? externalUrl = null;
            if (service.Remove("externalUrl", out var url) && !Uri.TryCreate(Text(url, "externalUrl"), UriKind.Absolute, out externalUrl))
            {
                throw new FormatException("Expected an absolute URL for externalUrl.");
            }

            Fields(service, "Forgejo service", "id", "type", "host", "storageRoot", "database", "httpNetwork", "httpPort");
            return new ForgejoService(Field("id"), Field("host"), Field("storageRoot"), Field("database"), Field("httpNetwork"), Port(service, "httpPort"))
            {
                Backup = backup,
                ExternalUrl = externalUrl,
                Ssh = ssh
            };
        }

        throw new FormatException("Unsupported service type.");
    }

    private static int Port(JsonObject mapping, string field)
        => int.TryParse(Text(mapping[field], field), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"Expected an integer for {field}.");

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
        HostManagement? management = null;
        if (node is JsonObject mapping && mapping.Remove("management", out var access))
        {
            var fields = Fields(access, "management", "network", "port", "user", "knownHostsFile", "identityEnvironment", "project", "stagingRoot", "stateRoot");
            string Field(string key) => Text(fields[key], key);
            var ssh = new ManagementSsh(Field("network"), Port(fields, "port"), Field("user"), Field("knownHostsFile"), Field("identityEnvironment"));
            management = new HostManagement(ssh, Field("project"), Field("stagingRoot"), Field("stateRoot"));
        }

        var host = Fields(node, "host", "id", "roles", "addresses", "hardwareFacts");
        return new InventoryHost(
            Text(host["id"], "host id"),
            Sequence(host, "roles", role => Text(role, "host role")),
            Sequence(host, "addresses", ReadAddress),
            TextMap(host["hardwareFacts"], "hardwareFacts"))
        { Management = management };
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
