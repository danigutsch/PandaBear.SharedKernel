using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the operator observed of the standby host: the environment of each stack and the host-wide variables a bind may be read from.</summary>
/// <param name="Environments">The environment of each stack, by stack name.</param>
/// <param name="Variables">The host-wide variables, by name.</param>
internal sealed record StandbyAccessObservation(IReadOnlyDictionary<string, JsonObject> Environments, JsonObject Variables)
{
    /// <summary>Reads the observation from the JSON that the operator supplied.</summary>
    /// <exception cref="FormatException">The observation is of another version, incomplete or holds an unknown or invalid value.</exception>
    internal static StandbyAccessObservation Read(JsonNode? node)
    {
        var root = PolicyNodes.Object(node, "The observation");
        PolicyNodes.Exact(root, "The observation", ["version", "stacks"], ["variables"]);
        if (PolicyNodes.Get(root, "version") is not JsonValue version || !version.TryGetValue<long>(out var number) || number != 1)
        {
            throw new FormatException("Only version 1 of the observation is supported.");
        }

        var environments = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var item in PolicyNodes.Array(PolicyNodes.Get(root, "stacks"), "stacks"))
        {
            var stack = PolicyNodes.Object(item, "An observed stack");
            PolicyNodes.Exact(stack, "An observed stack", ["name"], ["env"]);
            var environment = stack.ContainsKey("env") ? PolicyNodes.Object(PolicyNodes.Get(stack, "env"), "A stack's env") : new JsonObject();
            if (!environments.TryAdd(PolicyNodes.Required(PolicyNodes.Get(stack, "name"), "A stack name"), environment))
            {
                throw new FormatException("A stack name must be unique.");
            }
        }

        return new(environments, root.ContainsKey("variables") ? PolicyNodes.Object(PolicyNodes.Get(root, "variables"), "variables") : new JsonObject());
    }
}
