using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests;

/// <summary>Loads the synthetic standby artifact captured from Aspire and applies one explicit field mutation.</summary>
internal static class AuthentikArtifactFixture
{
    /// <summary>The independently declared fixture database system ID.</summary>
    internal const string SystemIdentifier = "5917538123951982639";

    /// <summary>Reads the same site declaration and native resource fields used by the real publisher.</summary>
    internal static async Task<(Inventory Site, JsonObject Native)> Load(CancellationToken ct)
    {
        var site = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml"), ct);
        var parsed = InventoryYamlReader.Read(site + "  standby: {systemIdentifier: '" + SystemIdentifier + "'}\n");
        var native = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Fixtures", "authentik-standby-compose.json"), ct);
        return (parsed.ShouldBeSuccess(), JsonNode.Parse(native)!.AsObject());
    }

    /// <summary>Replaces or removes one resource property or sequence element in the captured native artifact.</summary>
    internal static void Change(JsonObject native, string path, string? json)
    {
        var fields = path.Split('/');
        var parent = (JsonNode)native;
        foreach (var field in fields[..^1])
        {
            parent = parent is JsonArray array ? array[int.Parse(field, System.Globalization.CultureInfo.InvariantCulture)]! : parent[field]!;
        }

        var key = fields[^1];
        var replacement = json is null ? null : JsonNode.Parse(json);
        if (parent is JsonArray elements)
        {
            elements[int.Parse(key, System.Globalization.CultureInfo.InvariantCulture)] = replacement;
        }
        else if (json is null)
        {
            parent.AsObject().Remove(key).ShouldBeTrue();
        }
        else
        {
            parent[key] = replacement;
        }
    }
}
