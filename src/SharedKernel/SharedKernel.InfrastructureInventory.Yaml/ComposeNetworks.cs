using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Verifies the private project bridge and only the user-defined external network attachments selected by the site.</summary>
internal static class ComposeNetworks
{
    /// <summary>Checks each logical network declaration and its native ownership.</summary>
    internal static bool MatchProject(JsonObject networks, InventoryService[] declared)
    {
        if (networks["aspire"] is not JsonObject { Count: 1 } bridge || (string?)bridge["driver"] != "bridge")
        {
            return false;
        }

        var external = declared.SelectMany(service => service.ExternalNetworks).ToHashSet(StringComparer.Ordinal);
        return networks.Count == external.Count + 1
            && external.All(name => networks[name] is JsonObject { Count: 1 } network && (string?)network["external"] == "true");
    }

    /// <summary>Checks every service attachment and rejects undeclared or duplicated networks.</summary>
    internal static bool MatchService(JsonNode? value, InventoryService service)
    {
        if (value is not JsonArray attached || attached.Count != service.ExternalNetworks.Count + 1)
        {
            return false;
        }

        HashSet<string> expected = ["aspire", .. service.ExternalNetworks];
        return attached.All(item => item is JsonValue entry && entry.TryGetValue<string>(out var name) && expected.Remove(name));
    }
}
