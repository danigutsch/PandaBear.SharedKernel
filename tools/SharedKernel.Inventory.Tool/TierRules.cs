using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The resilience tiers a site allows, and the tier that each app declares.</summary>
/// <param name="Allowed">The values that a tier may take.</param>
/// <param name="Assignments">The tier of each app, by app name.</param>
/// <param name="See">Where the rule is decided, appended to the message of a missing tier, or <see langword="null"/>.</param>
internal sealed record TierRules(IReadOnlyList<JsonNode?> Allowed, JsonObject Assignments, string? See);
