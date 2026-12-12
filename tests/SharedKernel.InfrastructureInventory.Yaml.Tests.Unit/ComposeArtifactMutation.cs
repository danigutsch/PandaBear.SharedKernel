using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Mutates one exact field of a captured native Compose document.</summary>
internal static class ComposeArtifactMutation
{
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
