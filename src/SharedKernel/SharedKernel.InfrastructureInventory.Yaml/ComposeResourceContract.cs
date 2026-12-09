using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks an exact native role, allowing equivalent ordering of its declared binds.</summary>
internal static class ComposeResourceContract
{
    /// <summary>Records the digest only when every deployed field matches its expected contract.</summary>
    internal static bool Add(string name, JsonObject expected, JsonObject services, Dictionary<string, string> images)
    {
        if (services[name] is not JsonObject actual || actual.Count != expected.Count || !expected.All(field => field.Key == "volumes"
            ? SameMounts(actual[field.Key], field.Value!.AsArray()) : JsonNode.DeepEquals(actual[field.Key], field.Value)))
        {
            return false;
        }

        return images.TryAdd(name, (string)expected["image"]!);
    }

    private static bool SameMounts(JsonNode? mounts, JsonArray expected) => mounts is JsonArray actual && actual.Count == expected.Count
        && expected.All(required => actual.Any(candidate => JsonNode.DeepEquals(candidate, required)));

    /// <summary>Builds the bind mapping with explicit read-only mode.</summary>
    internal static JsonObject Bind(string source, string target, bool readOnly) => new()
    {
        ["type"] = "bind",
        ["source"] = source,
        ["target"] = target,
        ["read_only"] = readOnly ? "true" : "false"
    };

    /// <summary>Builds the native readiness contract, including all timings.</summary>
    internal static JsonObject Health(string[] command, string interval, string timeout, string retries, string start) => new()
    {
        ["test"] = Sequence(command),
        ["interval"] = interval,
        ["timeout"] = timeout,
        ["retries"] = retries,
        ["start_period"] = start
    };

    /// <summary>Builds the literal ordered native argument vector.</summary>
    internal static JsonArray Sequence(string[] values) => new(values.Select(value => (JsonNode?)value).ToArray());
}
