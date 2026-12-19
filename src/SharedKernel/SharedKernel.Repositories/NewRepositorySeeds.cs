using System.Globalization;
using SharedKernel.DevContainers;

namespace SharedKernel.Repositories;

/// <summary>
/// The neutral files that <c>new</c> writes once and never manages afterwards: formats without a comment for the
/// managed-file marker, and files the owner is expected to edit. They name no owner, forge, or registry other than nuget.org.
/// </summary>
internal static class NewRepositorySeeds
{
    private const string Agents = """
        # Agent instructions

        Instructions for coding agents working in @@name@@.

        ## Principles

        - Make the smallest change that fully solves the task and fix the root cause.
        - Read the code and tests around a change before editing.
        - Never commit secrets or personal data.

        ## Workflow

        - Work in a Git worktree, not in the main checkout.
        - Run the checks before calling a change done, and report what actually ran.
        - Use Conventional Commits.

        ## Where to look

        - `README.md` for how to build, test, and run.
        """;

    private const string GlobalJson = """
        {
          "sdk": {
            "version": "@@sdk@@",
            "rollForward": "disable",
            "errorMessage": "Install .NET SDK @@sdk@@, the version that global.json pins."
          }@@runner@@
        }
        """;

    private const string TestRunner = """
        ,
          "test": {
            "runner": "Microsoft.Testing.Platform"
          }
        """;

    private const string NugetConfig = """
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
          </packageSources>
          <auditSources>
            <clear />
            <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
          </auditSources>
          <packageSourceMapping>
            <packageSource key="nuget.org">
              <package pattern="*" />
            </packageSource>
          </packageSourceMapping>
        </configuration>
        """;

    private const string BuildProps = """
        <Project>
          <PropertyGroup>
            <TargetFramework>net@@major@@.0</TargetFramework>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
            <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
            <AnalysisMode>All</AnalysisMode>
            <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
            <NuGetAudit>true</NuGetAudit>
            <NuGetAuditMode>all</NuGetAuditMode>
            <RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>
          </PropertyGroup>
          <PropertyGroup Condition="'$(CI)' == 'true'">
            <ContinuousIntegrationBuild>true</ContinuousIntegrationBuild>
            <RestoreLockedMode>true</RestoreLockedMode>
          </PropertyGroup>
        </Project>
        """;

    private const string Checks = """
        {
          "lanes": []
        }
        """;

    private const string AllowedSigners = """
        # Add the SSH public keys allowed to sign commits in this repository.
        # Each entry has a principal, optional OpenSSH key constraints, and the public key.
        """;

    private const string PublicationGuardSeed = """
        {
          "version": 1,
          "neverTrack": [".config/publication-guard.local.patterns"],
          "patterns": [],
          "allowlist": []
        }
        """;

    private const string CentralPackages = """
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
          </PropertyGroup>
        </Project>
        """;

    private const string AgentWork = """
        {
          "version": 1,
          "image": "@@image@@",
          "setup": [["dotnet", "restore", "--locked-mode"]],
          "test": ["dotnet", "test", "--no-restore"],
          "testPaths": ["tests"],
          "checks": [{ "name": "format", "command": ["dotnet", "format", "--verify-no-changes", "--no-restore"] }]
        }
        """;

    /// <summary>Gets the write-once features in catalog order.</summary>
    internal static IReadOnlyList<RepositoryFeature> Features { get; } =
        [RepositoryFeature.Agents, RepositoryFeature.GlobalJson, RepositoryFeature.NugetConfig, RepositoryFeature.BuildProps,
            RepositoryFeature.CheckRunner, RepositoryFeature.PublicationGuard, RepositoryFeature.SignatureVerifier,
            RepositoryFeature.CentralPackages, RepositoryFeature.ToolManifest, RepositoryFeature.AgentWork];

    /// <summary>Renders catalog seeds and validates the caller's tool manifest and local feed before any files are written or compared.</summary>
    /// <exception cref="InvalidOperationException">A selected source or its policy is invalid or missing.</exception>
    internal static async Task<IReadOnlyList<(string Path, string Content)>> RenderWithSources(
        string repositoryName, IReadOnlyCollection<RepositoryFeature> features, SdkVersion? sdk, RepositoryPolicySources? sources, CancellationToken cancellationToken)
    {
        var nugetConfig = ScaffoldNuGetFeed.Render(NugetConfig, features.Contains(RepositoryFeature.NugetConfig), sources);
        IReadOnlyList<(string Path, string Content)> files = [.. Render(repositoryName, features, sdk, nugetConfig), .. RenderAgentWork(features, sources?.AgentImage)];
        var toolManifestSource = sources?.ToolManifestSource;
        if (!features.Contains(RepositoryFeature.ToolManifest))
        {
            return toolManifestSource is null ? files : throw new InvalidOperationException("--tool-manifest-source requires the tool-manifest feature.");
        }

        if (string.IsNullOrWhiteSpace(toolManifestSource))
        {
            throw new InvalidOperationException("The tool-manifest feature requires --tool-manifest-source.");
        }

        var manifest = await ScaffoldToolManifest.Read(toolManifestSource, cancellationToken).ConfigureAwait(false);
        return [.. files, (ScaffoldToolManifest.Path, manifest)];
    }

    /// <summary>Renders the files of the selected seed features in catalog order, each with LF line endings and a final newline.</summary>
    /// <param name="repositoryName">The validated repository name.</param>
    /// <param name="features">The selected features; features that are not seeds are ignored.</param>
    /// <param name="sdk">The SDK version; required when a selected feature needs it.</param>
    /// <param name="nugetConfig">The NuGet configuration rendered with the caller's selected feed policy.</param>
    private static IReadOnlyList<(string Path, string Content)> Render(string repositoryName, IReadOnlyCollection<RepositoryFeature> features, SdkVersion? sdk, string nugetConfig) =>
        [.. Features.Where(features.Contains)
            .SelectMany(feature => RenderFeature(feature, repositoryName, sdk, nugetConfig))
            .Select(static f => (f.Path, f.Content.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n"))];

    private static IReadOnlyList<(string Path, string Content)> RenderFeature(RepositoryFeature feature, string repositoryName, SdkVersion? sdk, string nugetConfig)
    {
        if (feature == RepositoryFeature.Agents)
        {
            return [("AGENTS.md", Agents.Replace("@@name@@", repositoryName, StringComparison.Ordinal))];
        }

        if (feature == RepositoryFeature.GlobalJson)
        {
            return [("global.json", RenderGlobalJson(Required(sdk)))];
        }

        if (feature == RepositoryFeature.NugetConfig)
        {
            return [("NuGet.Config", nugetConfig)];
        }

        if (feature == RepositoryFeature.BuildProps)
        {
            return [("Directory.Build.props", BuildProps.Replace("@@major@@", Required(sdk).Major.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))];
        }

        if (feature == RepositoryFeature.CheckRunner)
        {
            return [(TrackedCheckRunner.ConfigurationPath, Checks)];
        }

        if (feature == RepositoryFeature.PublicationGuard)
        {
            return [(PublicationGuard.PolicyPath, PublicationGuardSeed), (".config/.gitignore", "/publication-guard.local.patterns")];
        }

        if (feature == RepositoryFeature.SignatureVerifier)
        {
            return [(CommitSignatureVerifier.SignerPath, AllowedSigners)];
        }

        return feature == RepositoryFeature.CentralPackages ? [("Directory.Packages.props", CentralPackages)] : [];
    }

    /// <exception cref="InvalidOperationException">The image is missing, is not pinned, or is given without the feature.</exception>
    private static IReadOnlyList<(string Path, string Content)> RenderAgentWork(IReadOnlyCollection<RepositoryFeature> features, string? image)
    {
        if (!features.Contains(RepositoryFeature.AgentWork))
        {
            return image is null ? [] : throw new InvalidOperationException("--agent-image requires the agent-work feature.");
        }

        return DevcontainerImageConfiguration.IsDigestPinned(image)
            ? [(AgentConfigurationFile.RelativePath, AgentWork.Replace("@@image@@", image, StringComparison.Ordinal) + "\n")]
            : throw new InvalidOperationException("The agent-work feature requires --agent-image with an image pinned by digest: @sha256: and 64 lowercase hexadecimal digits.");
    }

    private static string RenderGlobalJson(SdkVersion version) => GlobalJson
        .Replace("@@sdk@@", version.Value, StringComparison.Ordinal)
        .Replace("@@runner@@", version.Major >= 10 ? TestRunner : string.Empty, StringComparison.Ordinal);

    private static SdkVersion Required(SdkVersion? sdk) =>
        sdk ?? throw new InvalidOperationException("A selected feature needs an SDK version; the caller validates this before rendering.");
}
