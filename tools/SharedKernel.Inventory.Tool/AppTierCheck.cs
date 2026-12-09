using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Every observed app must state what happens to it when its host is down, and the statement must be one of the declared tiers.</summary>
internal static class AppTierCheck
{
    /// <summary>Returns one verdict for each observed app.</summary>
    internal static IEnumerable<SmokeVerdict> Run(TierRules rules, AppAccessObservation observation)
    {
        foreach (var name in observation.Values.Keys)
        {
            var tier = PolicyNodes.Get(rules.Assignments, name);
            var label = $"tier {name}";
            if (tier is null)
            {
                yield return SmokeVerdict.Fail($"{label}: app {name} declares no resilience tier{(rules.See is null ? string.Empty : $" ({rules.See})")}");
            }
            else if (!rules.Allowed.Any(allowed => JsonNode.DeepEquals(allowed, tier)))
            {
                yield return SmokeVerdict.Fail($"{label}: tier {PolicyNodes.Brief(tier)} is not one of [{string.Join(", ", rules.Allowed.Select(PolicyNodes.Brief))}]");
            }
            else
            {
                yield return SmokeVerdict.Pass($"{label}: tier={PolicyNodes.Brief(tier)}");
            }
        }
    }
}
