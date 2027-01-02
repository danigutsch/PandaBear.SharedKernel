using SharedKernel.Forge;

namespace SharedKernel.Repositories;

/// <summary>Supplies optional caller-owned policy templates for a new repository.</summary>
/// <param name="LicenseSource">The source file for <c>LICENSE</c>.</param>
/// <param name="SecuritySource">The source file for <c>SECURITY.md</c>.</param>
/// <param name="CodeOwnersSource">The source file for <c>CODEOWNERS</c>.</param>
/// <param name="Owner">The value of the optional <c>@@owner@@</c> placeholder.</param>
/// <param name="CopyrightHolder">The value of the optional <c>@@copyrightHolder@@</c> placeholder.</param>
public sealed record RepositoryPolicySources(
    string? LicenseSource = null,
    string? SecuritySource = null,
    string? CodeOwnersSource = null,
    string? Owner = null,
    string? CopyrightHolder = null)
{
    /// <summary>Gets the optional forge for pull request and issue templates.</summary>
    public ForgeKind? Forge { get; init; }

    /// <summary>Gets the path to the optional caller-owned JSON policy for the selected forge's CI workflow.</summary>
    public string? CiPolicySource { get; init; }

    /// <summary>Gets the path to the native local .NET tool manifest supplied for the tool-manifest feature.</summary>
    public string? ToolManifestSource { get; init; }

    /// <summary>Gets the directories of the packs, each with a <c>repo-pack.json</c>.</summary>
    public IReadOnlyList<string> Packs { get; init; } = [];

    /// <summary>Gets the values that the packs need, by name.</summary>
    public IReadOnlyDictionary<string, string> PackValues { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the repository-relative local NuGet feed to add to the nuget-config seed.</summary>
    public string? NuGetLocalFeed { get; init; }

    /// <summary>Gets the exact package IDs and prefix patterns mapped to the local NuGet feed.</summary>
    public IReadOnlyList<string> NuGetLocalPackages { get; init; } = [];
}
