using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the operator observed of a site's apps: each app's configuration values, which apps are actively run, and the places that assert where a service runs.</summary>
/// <param name="Values">The configuration values of each app, by app name, in the order observed.</param>
/// <param name="Active">The apps that the site actively runs.</param>
/// <param name="StandbyStacks">The services that the standby host runs.</param>
/// <param name="StandbyExposed">The services that the standby host's access policy names.</param>
/// <param name="ReplicationPrimaries">The apps whose database the standby host streams from.</param>
internal sealed record AppAccessObservation(IReadOnlyDictionary<string, JsonObject> Values, IReadOnlySet<string> Active, IReadOnlySet<string> StandbyStacks, IReadOnlySet<string> StandbyExposed, IReadOnlySet<string> ReplicationPrimaries)
{
    /// <summary>Reads the observation from the JSON that the operator supplied.</summary>
    /// <exception cref="FormatException">The observation is of another version, incomplete or holds an unknown or invalid value.</exception>
    internal static AppAccessObservation Read(JsonNode? node)
    {
        var root = PolicyNodes.Object(node, "The observation");
        PolicyNodes.Exact(root, "The observation", ["version", "apps"], ["standbyStacks", "standbyExposed", "replicationPrimaries"]);
        if (PolicyNodes.Get(root, "version") is not JsonValue version || !version.TryGetValue<long>(out var number) || number != 1)
        {
            throw new FormatException("Only version 1 of the observation is supported.");
        }

        var values = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in PolicyNodes.Array(PolicyNodes.Get(root, "apps"), "apps"))
        {
            var app = PolicyNodes.Object(item, "An observed app");
            PolicyNodes.Exact(app, "An observed app", ["name", "values"], ["active"]);
            var name = PolicyNodes.Required(PolicyNodes.Get(app, "name"), "An observed app name");
            if (!values.TryAdd(name, PolicyNodes.Object(PolicyNodes.Get(app, "values"), "An observed app's values")))
            {
                throw new FormatException("An observed app name must be unique.");
            }

            if (IsActive(app))
            {
                active.Add(name);
            }
        }

        return new(values, active, Names(root, "standbyStacks"), Names(root, "standbyExposed"), Names(root, "replicationPrimaries"));
    }

    private static bool IsActive(JsonObject app)
        => !app.ContainsKey("active") || PolicyNodes.Kind(PolicyNodes.Get(app, "active")) switch
        {
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.False => false,
            _ => throw new FormatException("An observed app's active flag must be true or false.")
        };

    private static HashSet<string> Names(JsonObject root, string name)
        => root.ContainsKey(name)
            ? [.. PolicyNodes.Array(PolicyNodes.Get(root, name), name).Select(item => PolicyNodes.Required(item, $"A name in {name}"))]
            : [];
}
