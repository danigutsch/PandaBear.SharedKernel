using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and walks the paths that a declaration uses to name a value inside an app's configuration.</summary>
internal static class PolicyPath
{
    /// <summary>Reads a path whose members are names or whole numbers, or returns <see langword="null"/> when the node is not such a list.</summary>
    internal static IReadOnlyList<PathStep>? Parse(JsonNode? node)
    {
        if (node is not JsonArray items)
        {
            return null;
        }

        var steps = new List<PathStep>(items.Count);
        foreach (var item in items)
        {
            switch (PolicyNodes.Kind(item))
            {
                case JsonValueKind.String:
                    steps.Add(PathStep.Key(item!.GetValue<string>()));
                    break;
                case JsonValueKind.Number when item!.AsValue().TryGetValue<long>(out var index) && index is >= 0 and <= int.MaxValue:
                    steps.Add(PathStep.At((int)index));
                    break;
                default:
                    return null;
            }
        }

        return steps;
    }

    /// <summary>Returns the steps joined with dots, as <c>ports.1.addresses</c>.</summary>
    internal static string Dotted(IEnumerable<PathStep> steps) => string.Join('.', steps.Select(step => step.Dotted()));

    /// <summary>Returns the steps with an index attached to the name before it, as <c>ports[1].addresses</c>.</summary>
    internal static string Indexed(IEnumerable<PathStep> steps)
    {
        var parts = new List<string>();
        foreach (var step in steps)
        {
            if (step.Name is not null)
            {
                parts.Add(step.Name);
            }
            else if (parts.Count == 0)
            {
                parts.Add($"[{step.Index.ToString(CultureInfo.InvariantCulture)}]");
            }
            else
            {
                parts[^1] = $"{parts[^1]}[{step.Index.ToString(CultureInfo.InvariantCulture)}]";
            }
        }

        return string.Join('.', parts);
    }

    /// <summary>Returns a key that is equal for equal paths, and that tells a name apart from an index.</summary>
    internal static string Identity(IEnumerable<PathStep> steps) => string.Join('/', steps.Select(step => step.Name is null ? "#" + step.Dotted() : "k" + step.Name));

    /// <summary>Follows a path and returns the value, or the reason that the path leads nowhere.</summary>
    internal static (JsonNode? Value, string? Error) Walk(JsonNode? root, IReadOnlyList<PathStep> path)
    {
        var current = root;
        for (var position = 0; position < path.Count; position++)
        {
            var before = Dotted(path.Take(position));
            var upTo = Dotted(path.Take(position + 1));
            var step = path[position];
            if (step.Name is null)
            {
                if (current is not JsonArray list)
                {
                    return (null, $"expected list at {Or(before)}");
                }

                if (step.Index < 0 || step.Index >= list.Count)
                {
                    return (null, $"list index out of range at {upTo}");
                }

                current = list[step.Index];
                continue;
            }

            if (current is not JsonObject mapping)
            {
                return (null, $"expected mapping at {Or(before)}");
            }

            if (!mapping.TryGetPropertyValue(step.Name, out current))
            {
                return (null, $"missing key at {upTo}");
            }
        }

        return (current, null);
    }

    private static string Or(string text) => text.Length == 0 ? "<root>" : text;
}
