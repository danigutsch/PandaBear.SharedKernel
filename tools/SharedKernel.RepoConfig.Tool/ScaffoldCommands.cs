using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that start a repository and keep its baseline files.</summary>
internal static class ScaffoldCommands
{
    /// <summary>Creates <c>baseline</c>.</summary>
    public static Command CreateBaselineCommand(RootOption root)
    {
        Command verify = new("verify", "Report managed baseline files that are missing, outdated, edited, or unmanaged.") { root };
        CommandExecution.SetGuardedAction(verify, async (parseResult, output, error, ct) =>
            await RepositoryBaseline.Verify(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        Option<bool> force = new("--force")
        {
            Description = "Write the files instead of previewing them. Never replaces an unmanaged or edited file unless its entry sets overwriteExisting."
        };
        Command apply = new("apply", "Create and update the managed baseline files from the consumer configuration. Previews unless --force is given.") { force, root };
        CommandExecution.SetGuardedAction(apply, async (parseResult, output, error, ct) => await RepositoryBaseline.Apply(
            root.GetExistingDirectory(parseResult), parseResult.GetValue(force), output, error, ct).ConfigureAwait(false));
        return new Command("baseline", "Verify or apply the repository baseline files: attributes, editor and ignore settings, README, templates, and wrappers.")
        {
            verify, apply
        };
    }

    /// <summary>Returns the absolute path of a policy source, or the value itself when it is missing.</summary>
    public static string? ResolvePolicySource(string? path, string workingDirectory) =>
        string.IsNullOrWhiteSpace(path) ? path : Path.GetFullPath(path, Path.GetFullPath(workingDirectory));

    /// <summary>Creates the option that names the tool manifest.</summary>
    public static Option<string?> ToolManifestSourceOption() =>
        new("--tool-manifest-source") { Description = "Path to the caller's local .NET tool manifest containing the expected tool pins." };

    /// <summary>Creates the option that names the local package feed.</summary>
    public static Option<string?> NuGetLocalFeedOption() =>
        new("--nuget-local-feed") { Description = "Repository-relative directory containing the packages mapped to the local NuGet source." };

    /// <summary>Creates the option that names the packages of the local feed.</summary>
    public static Option<string[]> NuGetLocalPackagesOption() =>
        new("--nuget-local-package") { Description = "Exact package ID or prefix ending in '*' to map to the local feed. Repeat for each pattern." };

    /// <summary>Creates the option that names the image for coding agents.</summary>
    public static Option<string?> AgentImageOption() =>
        new("--agent-image") { Description = "Container image, pinned by a SHA-256 digest, in which coding agents run the commands of the repository. Needed by the agent-work feature." };

    /// <summary>Creates <c>seed-drift</c>.</summary>
    public static Command CreateSeedDriftCommand(RepoConfigCommandLine environment, RootOption root)
    {
        Option<string?> name = new("--name")
        {
            Description = "Repository name for AGENTS.md. Defaults to the last segment of the repository path."
        };
        Option<string?> sdkVersion = new("--sdk-version")
        {
            Description = "Expected .NET SDK version for the global-json and build-props features."
        };
        Option<string[]> feature = new("--feature")
        {
            Description = "Write-once scaffold feature to compare. Repeat to compare several."
        };
        var toolManifestSource = ToolManifestSourceOption();
        var localFeed = NuGetLocalFeedOption();
        var localPackages = NuGetLocalPackagesOption();
        var agentImage = AgentImageOption();
        Command command = new("seed-drift", "Compare selected write-once files to the current catalog without changing them.")
        {
            name, sdkVersion, feature, root, toolManifestSource, localFeed, localPackages, agentImage
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) => await RepositorySeedDrift.RunWithSources(
            root.GetDirectory(parseResult),
            parseResult.GetValue(name),
            parseResult.GetValue(sdkVersion),
            parseResult.GetValue(feature) ?? [],
            new RepositoryPolicySources
            {
                ToolManifestSource = ResolvePolicySource(parseResult.GetValue(toolManifestSource), environment.WorkingDirectory),
                NuGetLocalFeed = parseResult.GetValue(localFeed),
                NuGetLocalPackages = parseResult.GetValue(localPackages) ?? [],
                AgentImage = parseResult.GetValue(agentImage)
            },
            output,
            ct).ConfigureAwait(false));
        return command;
    }
}
