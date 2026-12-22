using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Every observed app must state which host it belongs on, and the placements whose claim is visible in the app's own values are checked against them
/// rather than taken on trust. A placement that promises the app moves with its data directory alone fails when the app binds a path outside the data
/// root, and a placement that is pinned by such a path fails when nothing binds one.
/// </summary>
internal static class AppPlacementCheck
{
    /// <summary>Returns one verdict for each observed app.</summary>
    public static IEnumerable<SmokeVerdict> Run(PlacementRules rules, AppAccessSchema schema, AppAccessObservation observation)
    {
        var root = (rules.DataRoot ?? string.Empty).TrimEnd('/');
        return observation.Values.Select(app => Verdict(rules, root, schema.Path, app.Key, app.Value));
    }

    private static SmokeVerdict Verdict(PlacementRules rules, string root, string pathName, string name, JsonObject values)
    {
        var placement = PolicyNodes.Get(rules.Assignments, name);
        var label = $"placement {name}";
        if (placement is null)
        {
            return SmokeVerdict.Fail($"{label}: app {name} declares no placement{(rules.See is null ? string.Empty : $" ({rules.See})")}");
        }

        var shown = PolicyNodes.Text(placement) ?? string.Empty;
        if (!rules.Rules.TryGetValue(shown, out var rule))
        {
            return SmokeVerdict.Fail($"{label}: placement {PolicyNodes.Brief(placement)} is not one of [{string.Join(", ", rules.Rules.Keys.Order(StringComparer.Ordinal))}]");
        }

        var offRoot = root.Length == 0 ? [] : HostPaths(values, pathName).Where(path => !path.StartsWith(root + "/", StringComparison.Ordinal)).ToArray();
        return rule switch
        {
            // WHY: Both promise the app can be moved by its data directory alone, so a bind outside the root contradicts the claim.
            PlacementRule.Travels when offRoot.Length > 0 => SmokeVerdict.Fail($"{label}: app {name} is declared {shown} but binds [{string.Join(", ", offRoot)}], which does not travel with the app"),
            PlacementRule.Pinned when offRoot.Length == 0 => SmokeVerdict.Fail($"{label}: app {name} is pinned {shown} but binds nothing outside {(root.Length == 0 ? "the data root" : root)}"),
            _ => SmokeVerdict.Pass($"{label}: placement={shown}")
        };
    }

    private static IEnumerable<string> HostPaths(JsonNode? node, string pathName) => node switch
    {
        JsonObject owner => owner.SelectMany(pair => pair.Key == pathName ? Own(pair.Value) : HostPaths(pair.Value, pathName)),
        JsonArray items => items.SelectMany(item => HostPaths(item, pathName)),
        _ => []
    };

    private static IEnumerable<string> Own(JsonNode? value) => PolicyNodes.Text(value) is { } path ? [path] : [];
}
