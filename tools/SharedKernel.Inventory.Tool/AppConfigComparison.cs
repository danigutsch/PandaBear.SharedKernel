using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Compares the configuration that is desired for an app with the configuration that is live, either along declared paths or as whole documents. The
/// live document carries values that the desired one never sets, so the paths pick out what is compared. The result names paths and verdicts and never a value.
/// </summary>
internal static class AppConfigComparison
{
    /// <summary>Reads the paths to compare: a list of lists whose members are names or whole numbers.</summary>
    /// <exception cref="FormatException">The node is not a list of such paths.</exception>
    internal static IReadOnlyList<IReadOnlyList<PathStep>> ReadPaths(JsonNode? node)
        => [.. PolicyNodes.Array(node, "The paths").Select(item => PolicyPath.Parse(item) ?? throw new FormatException("Every path must be a list of names and whole numbers."))];

    /// <summary>Compares the documents and returns the result as JSON.</summary>
    internal static JsonObject Compare(JsonNode? desired, JsonNode? current, IReadOnlyList<IReadOnlyList<PathStep>> paths)
    {
        if (paths.Count == 0)
        {
            return new JsonObject { ["mode"] = "full", ["equal"] = JsonNode.DeepEquals(current, desired), ["comparisons"] = new JsonArray(), ["differingPaths"] = new JsonArray() };
        }

        var comparisons = new JsonArray();
        var differing = new JsonArray();
        foreach (var path in paths)
        {
            var (want, desiredError) = PolicyPath.Walk(desired, path);
            var (have, currentError) = PolicyPath.Walk(current, path);
            var equal = desiredError is null && currentError is null && JsonNode.DeepEquals(want, have);
            var entry = new JsonObject { ["path"] = new JsonArray(path.Select(step => step.Name is null ? JsonValue.Create(step.Index) : JsonValue.Create(step.Name)).ToArray<JsonNode?>()), ["pathString"] = PolicyPath.Indexed(path), ["equal"] = equal };
            if (desiredError is not null)
            {
                entry["desiredError"] = desiredError;
            }

            if (currentError is not null)
            {
                entry["currentError"] = currentError;
            }

            comparisons.Add((JsonNode?)entry);
            if (!equal)
            {
                differing.Add((JsonNode?)JsonValue.Create(PolicyPath.Indexed(path)));
            }
        }

        return new JsonObject { ["mode"] = "paths", ["equal"] = differing.Count == 0, ["comparisons"] = comparisons, ["differingPaths"] = differing };
    }
}
