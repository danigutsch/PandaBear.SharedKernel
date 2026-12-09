using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one row of facts and checks its vocabulary. A row that is malformed fails that row only, never the run.</summary>
internal static class PlacementFactsReader
{
    /// <summary>Reads the row of one service.</summary>
    /// <param name="service">The service name.</param>
    /// <param name="row">The declared value.</param>
    /// <param name="hosts">The hosts that a pending move may name.</param>
    internal static PlacementFactsRow Read(string service, YamlValue row, PlacementHosts hosts)
    {
        if (PlacementText.IsNull(row))
        {
            return new(service, new PlacementFacts(), null);
        }

        if (row.Kind != YamlValueKind.Mapping || row.Tag is not null || row.Anchor is not null)
        {
            return Refused(service, $"{service}: facts must be a mapping of fact: value, not {PlacementText.Describe(row)}");
        }

        var map = new Dictionary<string, YamlValue>(StringComparer.Ordinal);
        foreach (var (key, value) in row.Entries)
        {
            if (key.Kind != YamlValueKind.Scalar || key.Text.Length == 0)
            {
                return Refused(service, $"{service}: a fact is named by a word, not {PlacementText.Describe(key)}");
            }

            if (!map.TryAdd(key.Text, value))
            {
                return Refused(service, $"{service}: fact '{key.Text}' is stated twice");
            }
        }

        var refusal = Unknown(service, map) ?? Booleans(service, map) ?? Pending(service, map, hosts) ?? Choices(service, map);
        if (refusal is not null)
        {
            return Refused(service, refusal);
        }

        var facts = Build(map);
        return PlacementContradictions.Find(service, facts) is { } contradiction ? Refused(service, contradiction) : new(service, facts, null);
    }

    private static PlacementFactsRow Refused(string service, string refusal) => new(service, null, refusal);

    private static string? Unknown(string service, Dictionary<string, YamlValue> map)
    {
        var unknown = map.Keys.Where(static key => !PlacementVocabulary.FactKeys.Contains(key)).Order(StringComparer.Ordinal).ToList();
        return unknown.Count == 0 ? null
            : $"{service}: fact(s) {PlacementText.List(unknown)} are not read by any gate - a placement argued on an unevaluated fact is not argued at all";
    }

    private static string? Booleans(string service, Dictionary<string, YamlValue> map)
    {
        foreach (var key in PlacementVocabulary.BooleanFacts)
        {
            if (map.TryGetValue(key, out var value) && !IsBoolean(value))
            {
                return $"{service}: {key} must be true or false, not {PlacementText.Describe(value)}";
            }
        }

        return Flag(map, "cpu_heavy") && Flag(map, "household_facing")
            ? $"{service}: cpu_heavy and household_facing pull to different hosts - a service that is both is split into two rows, not placed by whichever gate runs first"
            : null;
    }

    private static string? Pending(string service, Dictionary<string, YamlValue> map, PlacementHosts hosts)
        => Word(map, "pending_move") is { } value && !(value.Kind == YamlValueKind.Scalar && hosts.Contains(value.Text))
            ? $"{service}: pending_move names the destination host, one of {PlacementText.List(hosts.Names)}, not {PlacementText.Describe(value)}"
            : null;

    private static string? Choices(string service, Dictionary<string, YamlValue> map)
        => Choice(service, "pin", Word(map, "pin"), PlacementVocabulary.Pins)
            ?? Choice(service, "addon", Word(map, "addon"), PlacementVocabulary.Addons)
            ?? (map.TryGetValue("role", out var role) ? Choice(service, "role", role, PlacementVocabulary.Roles) : null);

    // One of a fixed vocabulary. A list or mapping is refused, never hashed.
    private static string? Choice(string service, string key, YamlValue? value, string[] allowed)
        => value is null || (value.Kind == YamlValueKind.Scalar && allowed.Contains(value.Text)) ? null
            : $"{service}: {key} {PlacementText.Describe(value)} is not one of {PlacementText.List(allowed)}";

    private static PlacementFacts Build(Dictionary<string, YamlValue> map) => new()
    {
        Pin = Word(map, "pin")?.Text,
        Addon = Word(map, "addon")?.Text,
        Role = map.TryGetValue("role", out var role) ? role.Text : PlacementVocabulary.Primary,
        PendingMove = Word(map, "pending_move")?.Text,
        Essential = Flag(map, "essential"),
        ReplicationPrimary = Flag(map, "replication_primary"),
        AutomationAdjacent = Flag(map, "automation_adjacent"),
        Proposal = Flag(map, "proposal"),
        CpuHeavy = Flag(map, "cpu_heavy"),
        HouseholdFacing = Flag(map, "household_facing"),
    };

    private static bool IsBoolean(YamlValue value) => value.Kind == YamlValueKind.Scalar && value.Tag is null && value.Anchor is null && value.IsPlain && value.Text is "true" or "false";

    private static bool Flag(Dictionary<string, YamlValue> map, string key) => map.TryGetValue(key, out var value) && value.Text == "true";

    // A fact that may be stated as null is the same as one that is not stated.
    private static YamlValue? Word(Dictionary<string, YamlValue> map, string key)
        => map.TryGetValue(key, out var value) && !PlacementText.IsNull(value) ? value : null;
}
