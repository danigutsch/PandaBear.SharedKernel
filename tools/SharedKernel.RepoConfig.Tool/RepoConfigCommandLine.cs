using System.CommandLine;
using System.Net.Http.Headers;
using SharedKernel.CommandLine;
using SharedKernel.DevContainers;
using SharedKernel.Processes;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the <c>repo</c> command tree from the working directory and the external services that the commands use.</summary>
/// <param name="WorkingDirectory">The directory that a relative or omitted <c>--root</c> resolves against.</param>
internal sealed record RepoConfigCommandLine(string WorkingDirectory)
{
    /// <summary>Gets the product that the requests to a forge name.</summary>
    public static ProductInfoHeaderValue UserAgent { get; } = new("sharedkernel-repo", "1.0");

    /// <summary>
    /// Gets the HTTP client for GitHub requests, or <see langword="null"/> to authenticate from the process environment.
    /// </summary>
    public HttpClient? HttpClient { get; init; }

    /// <summary>
    /// Gets the handler for Forgejo requests, which the command that uses it disposes, or <see langword="null"/> for one
    /// that refuses redirects.
    /// </summary>
    public HttpMessageHandler? ForgejoHandler { get; init; }

    /// <summary>
    /// Gets the Git repository adapter for automation steps, or <see langword="null"/> to run Git.
    /// </summary>
    public RoadmapGitRepository? GitRepository { get; init; }

    /// <summary>
    /// Gets the host for Podman commands, or <see langword="null"/> for the current machine.
    /// </summary>
    public PodmanDnsHost? PodmanHost { get; init; }

    /// <summary>
    /// Gets the runner for the isolated test command, or <see langword="null"/> for the default bounded runner.
    /// </summary>
    public IProcessRunner? IsolatedPodmanCommandRunner { get; init; }

    /// <summary>
    /// Gets how long a completed isolated run waits for its owned processes to exit after teardown, or <see langword="null"/> for the
    /// default.
    /// </summary>
    public TimeSpan? IsolatedPodmanOwnedProcessWait { get; init; }

    /// <summary>
    /// Gets the host that <c>verify-devcontainer</c> uses, or <see langword="null"/> for the current machine.
    /// </summary>
    public DevcontainerHost? DevcontainerHost { get; init; }

    /// <summary>
    /// Creates the root command. Actions write to the writers in the invocation configuration.
    /// </summary>
    public RootCommand Create()
    {
        var root = new RootOption(WorkingDirectory);
        var command = new RootCommand("Maintains repository roadmap configuration, GitHub projection, and repository checks.")
        {
            RoadmapCommands.CreateInitCommand(root),
            RoadmapCommands.CreateVerifyCommand(root),
            HostCommands.CreateTrackedCheckCommand(root),
            TrustCommandLine.CreateCommitSignatureCommand(root),
            TrustCommandLine.CreatePublicationGuardCommand(root),
            TrustCommandLine.CreateVerifyRetiredSignerCommand(),
            TrustCommandLine.CreateVerifySignerLabelsCommand(),
            SigningCommandLine.Create(this, root),
            TrustCommandLine.CreateClosingIssueCommand(this),
            RoadmapCommands.CreateDiffCommand(root),
            RoadmapCommands.CreateSetCommand(root),
            RoadmapCommands.CreateGetCommand(root),
            GitHubCommands.CreateGitHubCommand(this, root),
            AutomationCommands.CreateAutomationCommand(this, root),
            FileVerificationCommands.CreateVerifyTextEncodingCommand(root),
            FileVerificationCommands.CreateVerifyJsonCommand(root),
            FileVerificationCommands.CreateVerifyLineEndingsCommand(root),
            FileVerificationCommands.CreateVerifyLinksCommand(root),
            FileVerificationCommands.CreateVerifyReferencesCommand(root),
            FileVerificationCommands.CreateVerifyGherkinCommand(root),
            PolicyVerificationCommands.CreateVerifyActionPinsCommand(root),
            PolicyVerificationCommands.CreateVerifyDependabotCommand(root),
            PolicyVerificationCommands.CreateVerifyMsBuildOverridesCommand(root),
            PolicyVerificationCommands.CreateVerifyTestTaxonomyCommand(this, root),
            PolicyVerificationCommands.CreateVerifyTargetFrameworksCommand(root),
            PolicyVerificationCommands.CreateVerifyAnalyzerPolicyCommand(root),
            HostCommands.CreateVerifyPodmanDnsCommand(this),
            IsolatedPodmanCommand.Create(this),
            ResourceBudgetCommandLine.Create(),
            SecurityCommandLine.Create(root),
            DependencyCommands.CreateDependencyCommand(this, root),
            HostCommands.CreateVerifyDevcontainerCommand(this, root),
            ScaffoldCommands.CreateBaselineCommand(root),
            NewCommand.Create(this, root),
            ScaffoldCommands.CreateSeedDriftCommand(this, root),
            ExtractionCommands.CreateExtract(WorkingDirectory, root),
            ExtractionCommands.CreateVerify(root),
        };

        // WHY: Consumer caller tests run "[diagram] <command line>" to parse a command line without running it.
        command.Directives.Add(new DiagramDirective());
        return command;
    }
}
