using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The access policy that a site declares for its apps, validated completely before any observation is read.</summary>
/// <param name="File">The observation of the apps, and the directory that every file reference is resolved under.</param>
/// <param name="Schema">How the observed values spell their bind settings.</param>
/// <param name="Services">The service types and what each requires.</param>
/// <param name="Policy">The policy entries by name.</param>
/// <param name="CoverageSee">Where the coverage rule is decided, or <see langword="null"/>.</param>
/// <param name="Tiers">The resilience tiers, or <see langword="null"/> when the site declares none.</param>
/// <param name="Placement">The placements, or <see langword="null"/> when the site declares none.</param>
internal sealed record AppAccessDeclaration(AccessFile File, AppAccessSchema Schema, ServiceVocabulary Services, JsonObject Policy, string? CoverageSee, TierRules? Tiers, PlacementRules? Placement);
