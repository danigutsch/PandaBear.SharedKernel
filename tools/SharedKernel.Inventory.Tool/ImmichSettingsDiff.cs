using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares declared settings with the live ones key by key, and merges them without dropping a key that the declaration does not mention.</summary>
internal static class ImmichSettingsDiff
{
    private const int MaxShown = 120;

    /// <summary>Lists one line per declared value that the live settings do not hold, naming the path and, except for a credential, both values.</summary>
    internal static IReadOnlyList<string> Drift(JsonObject live, JsonObject want)
    {
        var lines = new List<string>();
        Collect(live, want, string.Empty, lines);
        return lines;
    }

    /// <summary>Returns a copy of <paramref name="live"/> in which every declared value is set; sections, keys and list entries not declared are left as they are.</summary>
    internal static JsonObject Merge(JsonObject live, JsonObject want)
    {
        var merged = (JsonObject)live.DeepClone();
        foreach (var (key, value) in want)
        {
            merged[key] = value is JsonObject nested ? Merge(merged[key] as JsonObject ?? new JsonObject(), nested) : value?.DeepClone();
        }

        return merged;
    }

    private static void Collect(JsonObject live, JsonObject want, string prefix, List<string> lines)
    {
        foreach (var (key, value) in want)
        {
            var path = prefix.Length == 0 ? key : prefix + "." + key;
            var current = live[key];
            if (value is JsonObject nested)
            {
                Collect(current as JsonObject ?? new JsonObject(), nested, path, lines);
            }
            else if (!JsonNode.DeepEquals(current, value))
            {
                lines.Add($"{path}: {Show(path, current)} (want {Show(path, value)})");
            }
        }
    }

    private static string Show(string path, JsonNode? node)
    {
        var text = path.Contains("secret", StringComparison.OrdinalIgnoreCase) ? "<hidden>" : node?.ToJsonString() ?? "<unset>";
        return ForgejoOutputText.Clean(text.Length > MaxShown ? text[..MaxShown] + "..." : text);
    }
}
