using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.Repositories;

/// <summary>
/// A group of baseline files or Git settings that <c>new</c> can write. Only the catalog values exist, so a parsed
/// feature is always valid.
/// </summary>
public sealed record RepositoryFeature
{
    /// <summary>A README skeleton.</summary>
    public static readonly RepositoryFeature Readme = new("readme", selectedByDefault: true);

    /// <summary>Ignore rules; the language selects their content.</summary>
    public static readonly RepositoryFeature Gitignore = new("gitignore", selectedByDefault: true);

    /// <summary>Line-ending and binary-file attributes.</summary>
    public static readonly RepositoryFeature Gitattributes = new("gitattributes", selectedByDefault: true);

    /// <summary>Editor settings.</summary>
    public static readonly RepositoryFeature Editorconfig = new("editorconfig", selectedByDefault: true);

    /// <summary>A tracked <c>pre-commit</c> hook, activated through <c>core.hooksPath</c>.</summary>
    public static readonly RepositoryFeature Hooks = new("hooks", selectedByDefault: true);

    /// <summary>A tracked <c>pre-push</c> hook that checks the tip of each updated ref.</summary>
    public static readonly RepositoryFeature PrePushHook = new("pre-push-hook", selectedByDefault: false);

    /// <summary>A tracked <c>commit-msg</c> hook that invokes the Conventional Commit verifier.</summary>
    public static readonly RepositoryFeature CommitMessageHook = new("commit-msg-hook", selectedByDefault: false);

    /// <summary>Neutral Git settings: default branch, fast-forward-only pulls, and pruning fetches.</summary>
    public static readonly RepositoryFeature GitConfig = new("git-config", selectedByDefault: true);

    /// <summary>
    /// Signed commits and tags over SSH. Not selected by default: signing needs a key that the caller provides, and
    /// commits fail without one.
    /// </summary>
    public static readonly RepositoryFeature SignedCommits = new("signed-commits", selectedByDefault: false);

    /// <summary>A neutral <c>AGENTS.md</c> skeleton that coding agents share, written once.</summary>
    public static readonly RepositoryFeature Agents = new("agents", selectedByDefault: true);

    /// <summary>A <c>global.json</c> that pins the .NET SDK, written once. Needs <c>--sdk-version</c>.</summary>
    public static readonly RepositoryFeature GlobalJson = new("global-json", selectedByDefault: true, RepositoryLanguage.Dotnet);

    /// <summary>A <c>NuGet.Config</c> that uses nuget.org only with source mapping, and as its only audit source, written once.</summary>
    public static readonly RepositoryFeature NugetConfig = new("nuget-config", selectedByDefault: true, RepositoryLanguage.Dotnet);

    /// <summary>A <c>Directory.Build.props</c> with strict compiler and analysis settings, written once. Needs <c>--sdk-version</c>.</summary>
    public static readonly RepositoryFeature BuildProps = new("build-props", selectedByDefault: true, RepositoryLanguage.Dotnet);

    /// <summary>A write-once <c>Directory.Packages.props</c> enabling NuGet Central Package Management.</summary>
    public static readonly RepositoryFeature CentralPackages = new("central-packages", selectedByDefault: false, RepositoryLanguage.Dotnet);

    /// <summary>A write-once local .NET tool manifest containing the caller's pinned tools.</summary>
    public static readonly RepositoryFeature ToolManifest = new("tool-manifest", selectedByDefault: false, RepositoryLanguage.Dotnet);

    /// <summary>An owner-editable configuration for tracked-file validation lanes.</summary>
    public static readonly RepositoryFeature CheckRunner = new("check-runner", selectedByDefault: false);

    /// <summary>An owner-editable seed for SSH signers authorized to verify commits.</summary>
    public static readonly RepositoryFeature SignatureVerifier = new("signature-verifier", selectedByDefault: false);

    /// <summary>An owner-editable staged publication policy and ignore entry for private patterns.</summary>
    public static readonly RepositoryFeature PublicationGuard = new("publication-guard", selectedByDefault: false);

    /// <summary>A pre-SDK launcher that verifies or explicitly installs the pinned .NET SDK.</summary>
    public static readonly RepositoryFeature SdkBootstrap = new("sdk-bootstrap", selectedByDefault: false, RepositoryLanguage.Dotnet);

    /// <summary>A write-once Dev Container configuration for a caller-selected digest-pinned image.</summary>
    public static readonly RepositoryFeature Devcontainer = new("devcontainer", selectedByDefault: false);

    /// <summary>
    /// The settings, the labels and, with a forge, the issue form that coding agents need to work on issues. Needs <c>--agent-image</c>.
    /// </summary>
    public static readonly RepositoryFeature AgentWork = new("agent-work", selectedByDefault: false, RepositoryLanguage.Dotnet);

    private RepositoryFeature(string id, bool selectedByDefault, RepositoryLanguage? requiredLanguage = null)
    {
        Id = id;
        SelectedByDefault = selectedByDefault;
        RequiredLanguage = requiredLanguage;
    }

    /// <summary>Gets every feature, in the order that files and settings are written and messages list them.</summary>
    public static IReadOnlyList<RepositoryFeature> All { get; } =
        [Readme, Gitignore, Gitattributes, Editorconfig, Hooks, GitConfig, SignedCommits, Agents, GlobalJson, NugetConfig, BuildProps,
            PrePushHook, CommitMessageHook, CheckRunner, PublicationGuard, SdkBootstrap, Devcontainer, SignatureVerifier, CentralPackages, ToolManifest, AgentWork];

    /// <summary>Gets the ID that the <c>--feature</c> option takes.</summary>
    public string Id { get; }

    /// <summary>Gets whether <c>new</c> selects the feature when no <c>--feature</c> option is given and the language fits.</summary>
    public bool SelectedByDefault { get; }

    /// <summary>Gets the language that the feature needs, or <see langword="null"/> when it works with every language.</summary>
    public RepositoryLanguage? RequiredLanguage { get; }

    /// <summary>Gets whether the feature needs <c>--sdk-version</c>.</summary>
    public bool NeedsSdkVersion => this == GlobalJson || this == BuildProps;

    /// <summary>Gets the features that <c>new</c> selects for <paramref name="language"/> when no <c>--feature</c> option is given.</summary>
    public static IReadOnlyList<RepositoryFeature> DefaultsFor(RepositoryLanguage language) =>
        [.. All.Where(feature => feature.SelectedByDefault && (feature.RequiredLanguage is null || feature.RequiredLanguage == language))];

    /// <summary>Looks up the feature with the ID <paramref name="text"/>, compared exactly.</summary>
    /// <returns><see langword="false"/> when no feature has that ID.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out RepositoryFeature? feature)
    {
        feature = All.FirstOrDefault(candidate => string.Equals(candidate.Id, text, StringComparison.Ordinal));
        return feature is not null;
    }
}
