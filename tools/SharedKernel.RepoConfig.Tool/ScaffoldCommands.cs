using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Forge;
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

    /// <summary>Creates the option that names the packs.</summary>
    public static Option<string[]> PackOption() =>
        new("--pack") { Description = "Directory with a repo-pack.json, whose files and labels the repository gets. Repeat to use several.", HelpName = "directory" };

    /// <summary>Creates the option that gives the values that the packs need.</summary>
    public static Option<string[]> PackValueOption()
    {
        Option<string[]> option = new("--pack-value") { Description = "A value that a selected pack needs. Repeat for each value.", HelpName = "name=value" };
        option.Validators.Add(static result =>
        {
            var names = result.Tokens.Select(static token => token.Value.Split('=', 2)).ToArray();
            if (names.Any(static parts => parts.Length != 2 || parts[0].Length == 0) || names.DistinctBy(static parts => parts[0]).Count() != names.Length)
            {
                result.AddError("--pack-value requires <name>=<value>, once for each name.");
            }
        });
        return option;
    }

    /// <summary>Creates the option that names the forge of the repository.</summary>
    public static Option<string?> ForgeOption(string description)
    {
        Option<string?> option = new("--forge") { Description = description };
        option.AcceptOnlyFromAmong("github", "forgejo");
        return option;
    }

    /// <summary>Returns the forge that <paramref name="id"/> names.</summary>
    public static ForgeKind? ParseForge(string? id) => id switch
    {
        "github" => ForgeKind.GitHub,
        "forgejo" => ForgeKind.Forgejo,
        _ => null,
    };

    /// <summary>Returns the absolute paths of the packs.</summary>
    public static IReadOnlyList<string> ResolvePacks(string[]? packs, string workingDirectory) =>
        [.. (packs ?? []).Select(pack => Path.GetFullPath(pack, Path.GetFullPath(workingDirectory)))];

    /// <summary>Returns the values by name.</summary>
    public static IReadOnlyDictionary<string, string> ParsePackValues(string[]? values) =>
        (values ?? []).Select(static value => value.Split('=', 2)).ToDictionary(static parts => parts[0], static parts => parts[1], StringComparer.Ordinal);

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
        var packs = PackOption();
        var packValues = PackValueOption();
        var forge = ForgeOption("Forge whose files of the packs are compared.");
        Command command = new("seed-drift", "Compare selected write-once files to the current catalog without changing them.")
        {
            name, sdkVersion, feature, root, toolManifestSource, localFeed, localPackages, packs, packValues, forge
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
                Packs = ResolvePacks(parseResult.GetValue(packs), environment.WorkingDirectory),
                PackValues = ParsePackValues(parseResult.GetValue(packValues)),
                Forge = ParseForge(parseResult.GetValue(forge)),
            },
            output,
            ct).ConfigureAwait(false));
        return command;
    }
}
