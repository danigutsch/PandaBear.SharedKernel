using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Forge;
using SharedKernel.Forgejo;
using SharedKernel.Repositories;
using SharedKernel.Repositories.Forgejo;
using SharedKernel.Repositories.GitHub;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that project the roadmap to GitHub and change issue links and labels.</summary>
internal static class GitHubCommands
{
    /// <summary>Creates <c>github</c>.</summary>
    public static Command CreateGitHubCommand(RepoConfigCommandLine environment, RootOption root)
    {
        Option<bool> force = new("--force")
        {
            Description = "Write the changes instead of previewing them. Validation still applies."
        };

        Command sync = new("sync", "Project roadmap items to GitHub issues and Projects. Previews unless --force is given.") { force, root };
        CommandExecution.SetGuardedAction(sync, async (parseResult, output, _, ct) => await SyncGitHub(
            root.GetExistingDirectory(parseResult),
            parseResult.GetValue(force),
            environment.HttpClient,
            output,
            ct).ConfigureAwait(false));

        Command reconcile = new("reconcile", "Update the reconciliation manifest from the open GitHub issues. Previews unless --force is given.") { force, root };
        CommandExecution.SetGuardedAction(reconcile, async (parseResult, output, _, ct) => await ReconcileGitHub(
            root.GetExistingDirectory(parseResult),
            parseResult.GetValue(force),
            environment.HttpClient,
            output,
            ct).ConfigureAwait(false));

        Command import = new("import", "Import the reconciled GitHub issue snapshot into roadmap items. Previews unless --force is given.") { force, root };
        CommandExecution.SetGuardedAction(import, async (parseResult, output, _, ct) => await ImportGitHub(
            root.GetExistingDirectory(parseResult),
            parseResult.GetValue(force),
            environment.HttpClient,
            output,
            ct).ConfigureAwait(false));

        return new Command("github", "Preview or write GitHub projection, reconciliation, import, issue links, and labels.")
        {
            sync, reconcile, import, CreateLinkSubissueCommand(environment), CreateSyncLabelsCommand(environment, root),
            CreateSyncSettingsCommand(environment, root),
            CreateVerifyEnvironmentProtectionCommand(environment)
        };
    }

    private static Command CreateVerifyEnvironmentProtectionCommand(RepoConfigCommandLine environment)
    {
        RepositoryOption repository = new("GitHub repository containing the environment, as owner/name.") { Required = true };
        Option<string> name = new("--environment") { Required = true, Description = "Exact GitHub environment name." };
        Command command = new("verify-environment-protection", "Verify that a GitHub environment requires reviewers and disables administrator bypass.")
        {
            repository, name
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) => await VerifyEnvironmentProtection(
            parseResult.GetRequiredValue(repository), parseResult.GetRequiredValue(name), environment.HttpClient, output, ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateSyncLabelsCommand(RepoConfigCommandLine environment, RootOption root)
    {
        RepositoryOption repository = new("Repository on --forge whose labels are synchronized, as owner/name.")
        {
            Required = true,
        };
        Option<bool> force = new("--force")
        {
            Description = "Create and update the labels instead of previewing them. Never deletes a label."
        };
        var forge = new ForgeOption("Forge that hosts --repository: github, or the address of a Forgejo instance, such as https://codeberg.org, whose token comes from FORGEJO_TOKEN.") { Required = true };
        Command command = new("sync-labels", "Create missing and update changed labels of a forge repository from the consumer configuration. Previews unless --force is given.")
        {
            repository, force, forge, root
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) => await (parseResult.GetRequiredValue(forge) is { Kind: ForgeKind.Forgejo } instance
            ? SyncForgejoLabels(
                root.GetExistingDirectory(parseResult),
                parseResult.GetRequiredValue(repository),
                instance.Server,
                parseResult.GetValue(force),
                environment.ForgejoHandler,
                output,
                ct)
            : SyncLabels(
                root.GetExistingDirectory(parseResult),
                parseResult.GetRequiredValue(repository),
                parseResult.GetValue(force),
                environment.HttpClient,
                output,
                ct)).ConfigureAwait(false));
        return command;
    }

    private static Command CreateSyncSettingsCommand(RepoConfigCommandLine environment, RootOption root)
    {
        RepositoryOption repository = new("GitHub repository whose settings are synchronized, as owner/name.") { Required = true };
        Option<bool> force = new("--force") { Description = "Write the settings instead of previewing them. Keeps rules and bypass actors that are not configured." };
        Command command = new("sync-settings", "Set how a GitHub repository merges and what its default branch requires, from the consumer configuration. Previews unless --force is given.")
        {
            repository, force, root
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) => await SyncSettings(
            root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(repository), parseResult.GetValue(force), environment.HttpClient, output, ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateLinkSubissueCommand(RepoConfigCommandLine environment)
    {
        RepositoryOption repository = new("GitHub repository containing both issues, as owner/name.")
        {
            Required = true,
        };
        Option<int> parent = new("--parent")
        {
            Required = true,
            Description = "Positive parent issue number."
        };
        Option<int> child = new("--child")
        {
            Required = true,
            Description = "Positive child issue number."
        };
        Option<bool> force = new("--force")
        {
            Description = "Create and verify the link instead of previewing it. Never replaces a parent."
        };
        Command command = new("link-subissue", "Link an existing issue to a parent in the same repository. Previews unless --force is given.")
        {
            repository, parent, child, force
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) => await LinkSubissue(
            parseResult.GetRequiredValue(repository), parseResult.GetRequiredValue(parent), parseResult.GetRequiredValue(child),
            parseResult.GetValue(force), environment.HttpClient, output, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Previews, or with <paramref name="force"/> applies, the sync of roadmap items to GitHub issues.</summary>
    private static async Task<int> SyncGitHub(string rootPath, bool force, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "sync");
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(rootPath), connection);
        var result = force
            ? await syncer.Apply(ct).ConfigureAwait(false)
            : await syncer.Preview(ct).ConfigureAwait(false);
        await CommandExecution.WriteMessages(output, result.Messages, ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Previews, or with <paramref name="force"/> applies, the reconciliation of roadmap items with their GitHub issues.</summary>
    private static async Task<int> ReconcileGitHub(string rootPath, bool force, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "reconciliation");
        var reconciler = new GitHubRoadmapReconciler(RoadmapProject.Load(rootPath), connection);
        var messages = force
            ? await reconciler.Apply(ct).ConfigureAwait(false)
            : await reconciler.Preview(ct).ConfigureAwait(false);
        await CommandExecution.WriteMessages(output, messages, ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Previews, or with <paramref name="force"/> applies, the import of GitHub issues into the roadmap.</summary>
    private static async Task<int> ImportGitHub(string rootPath, bool force, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "import");
        var intake = new GitHubRoadmapIntake(RoadmapProject.Load(rootPath), connection);
        var messages = force
            ? await intake.Apply(ct).ConfigureAwait(false)
            : await intake.Preview(ct).ConfigureAwait(false);
        await CommandExecution.WriteMessages(output, messages, ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Previews, or with <paramref name="force"/> writes, the merge settings and the branch ruleset of a GitHub repository.</summary>
    private static async Task<int> SyncSettings(string rootPath, string repository, bool force, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "settings sync");
        await GitHubSettingsSync.Run(rootPath, repository, connection, force, output, ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Previews, or with <paramref name="force"/> writes, the configured labels of a GitHub repository.</summary>
    private static async Task<int> SyncLabels(string rootPath, string repository, bool force, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "label sync");
        var store = new GitHubLabelStore(repository, connection);
        await RepositoryLabelSync.Run(rootPath, store, force, output, ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>
    /// Previews, or with <paramref name="force"/> writes, the configured labels of a repository on the Forgejo instance
    /// <paramref name="server"/>. A preview reads a public repository without a token; writing needs <c>FORGEJO_TOKEN</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="force"/> is set without <c>FORGEJO_TOKEN</c>, the repository is not <c>owner/name</c>, the
    /// configuration is invalid, or Forgejo rejects a request.
    /// </exception>
    private static async Task<int> SyncForgejoLabels(
        string rootPath,
        string repository,
        Uri server,
        bool force,
        HttpMessageHandler? handler,
        TextWriter output,
        CancellationToken ct)
    {
        // WHY: The CLI names the option; the store's ArgumentException names its parameter.
        if (!RepositoryName.TryParse(repository, out _, out _))
        {
            throw new InvalidOperationException("--repository must name a Forgejo repository as owner/name.");
        }

        var token = ForgejoToken.Find(Environment.GetEnvironmentVariable);
        if (force && token is null)
        {
            throw new InvalidOperationException($"Set FORGEJO_TOKEN to a token that may write the labels of {repository}; --force sent no request.");
        }

        handler ??= new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
        ForgejoLabelStore store;
        try
        {
            store = new ForgejoLabelStore(handler, server, repository, RepoConfigCommandLine.UserAgent, token);
        }
        catch
        {
            handler.Dispose();
            throw;
        }

        using (store)
        {
            await RepositoryLabelSync.Run(rootPath, store, force, output, ct).ConfigureAwait(false);
        }

        return 0;
    }

    /// <summary>Previews, or with <paramref name="force"/> creates and verifies, a sub-issue link.</summary>
    private static async Task<int> LinkSubissue(string repository, int parent, int child, bool force, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "subissue linking");
        await GitHubSubissueLinker.Run(repository, parent, child, force, connection, output, ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Verifies the exact environment's required-reviewer and administrator-bypass settings.</summary>
    private static async Task<int> VerifyEnvironmentProtection(string repository, string environment, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var ownedClient = httpClient is null ? GitHubConnections.CreateReadClient(RepoConfigCommandLine.UserAgent) : null;
        await GitHubEnvironmentProtectionVerifier.Verify(httpClient ?? ownedClient!, repository, environment, ct).ConfigureAwait(false);
        await output.WriteLineAsync("GitHub environment protection verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
