using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The direction observed but not declared: every address that an app's values publish must have a policy entry, and every host-networked app must be
/// covered by an entry that names the pin of its listeners. The first half closes the gap where a port nobody declared passes silently; the second keeps
/// the guard from disappearing with the ports it used to read.
/// </summary>
internal sealed class AppAccessCoverage(AppAccessDeclaration declaration, AppAccessObservation observation)
{
    /// <summary>Returns the verdicts of the published-address coverage, then those of the host-network coverage.</summary>
    internal IReadOnlyList<SmokeVerdict> Run() => [.. Addresses(), .. HostNetworks()];

    private IEnumerable<SmokeVerdict> Addresses()
    {
        var covered = new HashSet<(string App, string Path)>();
        foreach (var entry in declaration.Policy.Select(pair => pair.Value).OfType<JsonObject>())
        {
            if (PolicyPath.Parse(PolicyNodes.Get(entry, "path")) is { } path)
            {
                covered.Add((PolicyNodes.Text(PolicyNodes.Get(entry, "app")) ?? "None", PolicyPath.Identity(path)));
            }
        }

        foreach (var (name, values) in observation.Values)
        {
            foreach (var site in Sites(values, []))
            {
                var label = $"coverage {name}: path={PolicyPath.Dotted(site)}";
                yield return covered.Contains((name, PolicyPath.Identity(site)))
                    ? SmokeVerdict.Pass(label)
                    : SmokeVerdict.Fail($"{label}: published addresses have no policy entry{See(declaration.CoverageSee)}");
            }
        }
    }

    // An address list with no mode setting fails closed as published: an empty list binds every address, including a globally routable IPv6 one.
    private List<IReadOnlyList<PathStep>> Sites(JsonNode? node, IReadOnlyList<PathStep> path)
    {
        var sites = new List<IReadOnlyList<PathStep>>();
        var schema = declaration.Schema;
        switch (node)
        {
            case JsonObject owner:
                if (owner.ContainsKey(schema.Addresses) && PolicyNodes.Text(PolicyNodes.Get(owner, schema.Mode)) != schema.Exposed)
                {
                    sites.Add([.. path, PathStep.Key(schema.Addresses)]);
                }

                foreach (var (key, child) in owner)
                {
                    sites.AddRange(Sites(child, [.. path, PathStep.Key(key)]));
                }

                break;
            case JsonArray items:
                for (var index = 0; index < items.Count; index++)
                {
                    sites.AddRange(Sites(items[index], [.. path, PathStep.At(index)]));
                }

                break;
        }

        return sites;
    }

    private IEnumerable<SmokeVerdict> HostNetworks()
    {
        var covered = declaration.Policy
            .Select(pair => pair.Value)
            .OfType<JsonObject>()
            .Where(entry => PolicyNodes.Truthy(PolicyNodes.Get(entry, "pinnedBy")))
            .Select(entry => PolicyNodes.Text(PolicyNodes.Get(entry, "app")))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (name, values) in observation.Values.Where(pair => PolicyNodes.Truthy(PolicyNodes.Get(pair.Value, declaration.Schema.HostNetwork))))
        {
            yield return covered.Contains(name)
                ? SmokeVerdict.Pass($"host-network {name}: covered by a pinnedBy entry")
                : SmokeVerdict.Fail($"host-network {name}: {name} runs on the host network with no pinnedBy policy entry: its listeners are pinned by nothing this check can read");
        }
    }

    private static string See(string? reference) => reference is null ? string.Empty : $" ({reference})";
}
