using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The placements a site allows, what each one asserts, and the placement that each app declares.</summary>
/// <param name="Rules">The checkable meaning of each placement name.</param>
/// <param name="Assignments">The placement of each app, by app name.</param>
/// <param name="DataRoot">The directory that an app's own data lives under, or <see langword="null"/>.</param>
/// <param name="See">Where the rule is decided, appended to the message of a missing placement, or <see langword="null"/>.</param>
internal sealed record PlacementRules(IReadOnlyDictionary<string, PlacementRule> Rules, JsonObject Assignments, string? DataRoot, string? See);
