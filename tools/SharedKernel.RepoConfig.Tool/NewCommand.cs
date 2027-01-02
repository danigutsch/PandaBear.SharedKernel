using System.CommandLine;
using System.CommandLine.Parsing;
using SharedKernel.CommandLine;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>The <c>new</c> command.</summary>
internal sealed class NewCommand
{
    private readonly Option<string?> _name = new("--name")
    {
        Description = "Repository name for the README. Defaults to the last segment of --root."
    };

    private readonly Option<string> _branch = new("--branch")
    {
        Description = "Default branch name.",
        DefaultValueFactory = static _ => "main"
    };

    private readonly Option<string> _language = new("--language")
    {
        Description = "Language that selects feature content: " + string.Join(", ", RepositoryLanguage.All.Select(static l => l.Id)) + ".",
        DefaultValueFactory = static _ => RepositoryLanguage.None.Id
    };

    private readonly Option<string?> _sdkVersion = new("--sdk-version")
    {
        Description = "The .NET SDK version that global.json pins and Directory.Build.props targets, such as 10.0.100. Needed by the global-json and build-props features."
    };

    private readonly Option<string[]> _feature = new("--feature")
    {
        Description = "Exact feature list; repeat for each feature: " + string.Join(", ", RepositoryFeature.All.Select(static f => f.Id)) + ". The defaults select standard language features. Signing and additional hooks are optional."
    };

    private readonly Option<string[]> _with = new("--with")
    {
        Description = "Add a feature to the language defaults; repeat to add several. Cannot be combined with --feature.",
        HelpName = "feature"
    };

    private readonly Option<string?> _licenseSource = new("--license-source") { Description = "Path to the caller's LICENSE template." };

    private readonly Option<string?> _securitySource = new("--security-source") { Description = "Path to the caller's SECURITY.md template." };

    private readonly Option<string?> _codeOwnersSource = new("--codeowners-source") { Description = "Path to the caller's CODEOWNERS template." };

    private readonly Option<string?> _toolManifestSource = ScaffoldCommands.ToolManifestSourceOption();

    private readonly Option<string?> _localFeed = ScaffoldCommands.NuGetLocalFeedOption();

    private readonly Option<string[]> _localPackages = ScaffoldCommands.NuGetLocalPackagesOption();

    private readonly Option<string?> _owner = new("--owner")
    {
        Description = "Value for @@owner@@ in a supplied policy template."
    };

    private readonly Option<string?> _copyrightHolder = new("--copyright-holder")
    {
        Description = "Value for @@copyrightHolder@@ in a supplied policy template."
    };

    private readonly Option<string?> _devcontainerImage = new("--devcontainer-image")
    {
        Description = "SHA-256 digest-pinned image for the opt-in devcontainer feature.",
    };

    private readonly Option<string[]> _packs = ScaffoldCommands.PackOption();

    private readonly Option<string[]> _packValues = ScaffoldCommands.PackValueOption();

    private readonly Option<string?> _forge = ScaffoldCommands.ForgeOption("Place pull request and issue forms under github or forgejo paths.");

    private readonly Option<string?> _ciPolicy = new("--ci-policy")
    {
        Description = "Path to the caller's JSON policy for the selected forge's CI workflow."
    };

    private readonly Option<bool> _force = new("--force")
    {
        Description = "Write the repository instead of previewing it. Never replaces an existing file or Git setting."
    };

    private readonly RootOption _root;
    private readonly string _workingDirectory;

    private NewCommand(RootOption root, string workingDirectory)
    {
        _root = root;
        _workingDirectory = workingDirectory;
    }

    /// <summary>Creates the command.</summary>
    /// <param name="environment">What the commands use of the process.</param>
    /// <param name="root">The option that names the repository.</param>
    public static Command Create(RepoConfigCommandLine environment, RootOption root)
    {
        NewCommand inputs = new(root, environment.WorkingDirectory);
        Command command = new("new", "Start a repository: write the chosen baseline files and their consumer configuration, and initialize Git. Previews unless --force is given.")
        {
            inputs._name,
            inputs._branch,
            inputs._language,
            inputs._sdkVersion,
            inputs._feature,
            inputs._with,
            inputs._force,
            inputs._root,
            inputs._licenseSource,
            inputs._securitySource,
            inputs._codeOwnersSource,
            inputs._owner,
            inputs._copyrightHolder,
            inputs._devcontainerImage,
            inputs._forge,
            inputs._ciPolicy,
            inputs._toolManifestSource,
            inputs._localFeed,
            inputs._localPackages,
            inputs._packs,
            inputs._packValues,
        };
        command.Validators.Add(inputs.RefuseBothFeatureLists);
        CommandExecution.SetGuardedAction(command, inputs.Run);
        return command;
    }

    private void RefuseBothFeatureLists(CommandResult result)
    {
        if (result.GetResult(_feature) is not null && result.GetResult(_with) is not null)
        {
            result.AddError("--feature and --with cannot be combined.");
        }
    }

    private async Task<int> Run(ParseResult parseResult, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var languageId = parseResult.GetRequiredValue(_language);
        var featureIds = parseResult.GetValue(_feature) ?? [];
        if (parseResult.GetValue(_with) is { Length: > 0 } additions &&
            RepositoryLanguage.TryParse(languageId, out var repositoryLanguage))
        {
            featureIds = [.. RepositoryFeature.DefaultsFor(repositoryLanguage).Select(static item => item.Id), .. additions];
        }

        return await RepositoryScaffold.Run(
            _root.GetDirectory(parseResult),
            parseResult.GetValue(_name),
            parseResult.GetRequiredValue(_branch),
            languageId,
            parseResult.GetValue(_sdkVersion),
            featureIds,
            PolicySources(parseResult),
            parseResult.GetValue(_devcontainerImage),
            parseResult.GetValue(_force),
            output,
            error,
            ct).ConfigureAwait(false);
    }

    private RepositoryPolicySources PolicySources(ParseResult parseResult) =>
        new RepositoryPolicySources(
            ScaffoldCommands.ResolvePolicySource(parseResult.GetValue(_licenseSource), _workingDirectory),
            ScaffoldCommands.ResolvePolicySource(parseResult.GetValue(_securitySource), _workingDirectory),
            ScaffoldCommands.ResolvePolicySource(parseResult.GetValue(_codeOwnersSource), _workingDirectory),
            parseResult.GetValue(_owner),
            parseResult.GetValue(_copyrightHolder))
        {
            Forge = ScaffoldCommands.ParseForge(parseResult.GetValue(_forge)),
            CiPolicySource = ScaffoldCommands.ResolvePolicySource(parseResult.GetValue(_ciPolicy), _workingDirectory),
            ToolManifestSource = ScaffoldCommands.ResolvePolicySource(parseResult.GetValue(_toolManifestSource), _workingDirectory),
            NuGetLocalFeed = parseResult.GetValue(_localFeed),
            NuGetLocalPackages = parseResult.GetValue(_localPackages) ?? [],
            Packs = ScaffoldCommands.ResolvePacks(parseResult.GetValue(_packs), _workingDirectory),
            PackValues = ScaffoldCommands.ParsePackValues(parseResult.GetValue(_packValues)),
        };
}
