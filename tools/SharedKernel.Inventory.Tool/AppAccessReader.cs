using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declaration of the access policy of a site's apps.</summary>
internal static class AppAccessReader
{
    /// <summary>The names that a policy entry may hold.</summary>
    internal static readonly string[] EntryNames = ["app", "path", "expect", "type", "publishedAs", "reason", "remoteHumanAccess", "publicIngress", "pinnedBy", "everyAddressReason"];

    /// <summary>Reads and validates the whole declaration.</summary>
    /// <exception cref="FormatException">The declaration is incomplete, ambiguous or holds an unknown or invalid value.</exception>
    internal static async Task<AppAccessDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await AccessDeclarationFile.Root(path, ["observed", "schema", "serviceTypes", "policy"], ["references", "tiers", "resilienceTier", "placements", "placement", "dataRoot"], ct).ConfigureAwait(false);
        var references = root.ContainsKey("references") ? PolicyNodes.Object(PolicyNodes.Get(root, "references"), "references") : new JsonObject();
        PolicyNodes.Exact(references, "references", [], ["coverage", "tier", "placement"]);
        var policy = PolicyNodes.Object(PolicyNodes.Get(root, "policy"), "policy");
        if (policy.Count == 0)
        {
            throw new FormatException("The declaration has no policy entries, so nothing would be proven.");
        }

        foreach (var entry in policy.Select(pair => pair.Value).OfType<JsonObject>())
        {
            PolicyNodes.Exact(entry, "A policy entry", [], EntryNames);
        }

        return new(
            new(Path.GetDirectoryName(Path.GetFullPath(path))!, AccessDeclarationFile.Reference(PolicyNodes.Get(root, "observed"), "observed")),
            Schema(PolicyNodes.Get(root, "schema")),
            ServiceVocabulary.Read(PolicyNodes.Get(root, "serviceTypes")),
            policy,
            AccessDeclarationFile.OptionalText(references, "coverage"),
            Tiers(root, AccessDeclarationFile.OptionalText(references, "tier")),
            Placement(root, AccessDeclarationFile.OptionalText(references, "placement")));
    }

    private static AppAccessSchema Schema(JsonNode? node)
    {
        var fields = PolicyNodes.Object(node, "schema");
        PolicyNodes.Exact(fields, "schema", ["addresses", "mode", "exposed", "hostNetwork", "path"], []);
        string Field(string name) => PolicyNodes.Required(PolicyNodes.Get(fields, name), $"schema.{name}");
        return new(Field("addresses"), Field("mode"), Field("exposed"), Field("hostNetwork"), Field("path"));
    }

    private static TierRules? Tiers(JsonObject root, string? see)
    {
        if (!root.ContainsKey("tiers"))
        {
            return root.ContainsKey("resilienceTier") ? throw new FormatException("resilienceTier needs tiers, the values that a tier may take.") : null;
        }

        var allowed = PolicyNodes.Array(PolicyNodes.Get(root, "tiers"), "tiers");
        return allowed.Count == 0
            ? throw new FormatException("tiers must name at least one value.")
            : new([.. allowed.Select(item => item?.DeepClone())], root.ContainsKey("resilienceTier") ? PolicyNodes.Object(PolicyNodes.Get(root, "resilienceTier"), "resilienceTier") : new JsonObject(), see);
    }

    private static PlacementRules? Placement(JsonObject root, string? see)
    {
        if (!root.ContainsKey("placements"))
        {
            return root.ContainsKey("placement") || root.ContainsKey("dataRoot") ? throw new FormatException("placement and dataRoot need placements, the names that a placement may take.") : null;
        }

        var rules = new Dictionary<string, PlacementRule>(StringComparer.Ordinal);
        foreach (var (name, value) in PolicyNodes.Object(PolicyNodes.Get(root, "placements"), "placements"))
        {
            rules.Add(name, PolicyNodes.Text(value) switch
            {
                "free" => PlacementRule.Free,
                "travels" => PlacementRule.Travels,
                "pinned" => PlacementRule.Pinned,
                "moved" => PlacementRule.Moved,
                _ => throw new FormatException("A placement rule must be free, travels, pinned or moved.")
            });
        }

        return rules.Count == 0
            ? throw new FormatException("placements must name at least one placement.")
            : new(rules, root.ContainsKey("placement") ? PolicyNodes.Object(PolicyNodes.Get(root, "placement"), "placement") : new JsonObject(), AccessDeclarationFile.OptionalText(root, "dataRoot"), see);
    }
}
