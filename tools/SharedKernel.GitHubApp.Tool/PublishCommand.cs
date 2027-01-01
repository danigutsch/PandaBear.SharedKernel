using System.CommandLine;
using SharedKernel.Forge;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>publish</c> command: replays local commits through the GitHub API so that GitHub signs them.</summary>
internal static class PublishCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var repository = new RepositoryOption("The GitHub repository to publish to.");
        repository.Aliases.Add("--repo");
        repository.Required = true;
        var branch = new Option<string>("--branch") { Description = "The remote branch. It is created at the base commit when it does not exist.", HelpName = "name", Required = true };
        var baseRevision = new Option<string>("--base") { Description = "The commit that the remote branch starts from. It must exist on the remote.", HelpName = "ref", Required = true };
        var head = new Option<string>("--head") { Description = "The newest local commit to publish.", HelpName = "ref", Required = true };
        var directory = new DirectoryOption(hasAlternative: true);
        var tokenFile = new TokenFileOption();
        var force = new Option<bool>("--force") { Description = "Send the commits. Without it, publish only previews." };
        var command = new Command("publish", "Replay the local commits of <base>..<head> onto a remote branch, one API commit each, so that GitHub signs them. A preview unless --force is given.")
        {
            repository, branch, baseRevision, head, directory, tokenFile, force,
        };
        command.SetAction(async (parseResult, ct) => await CommandRun.Execute(
            parseResult,
            async output => await Run(parseResult, environment, new PublishOptions(repository, branch, baseRevision, head, new BearerOptions(directory, tokenFile), force), output, ct).ConfigureAwait(false)).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(ParseResult parseResult, GitHubAppEnvironment environment, PublishOptions options, TextWriter output, CancellationToken ct)
    {
        options.Bearer.RequireSource(parseResult, environment);
        var target = BranchTarget.Create(parseResult.GetRequiredValue(options.Repository), parseResult.GetRequiredValue(options.Branch));
        var reader = new GitCommitReader(environment.WorkingDirectory);
        var baseId = await reader.Resolve(parseResult.GetRequiredValue(options.Base), ct).ConfigureAwait(false);
        var headId = await reader.Resolve(parseResult.GetRequiredValue(options.Head), ct).ConfigureAwait(false);
        var commits = await reader.Read(baseId, headId, ct).ConfigureAwait(false);
        await Describe(commits, output, ct).ConfigureAwait(false);
        await WarnAboutWorkflows(commits, target.Branch, parseResult.InvocationConfiguration.Error, ct).ConfigureAwait(false);
        if (commits.Count == 0)
        {
            await CommandRun.Line(output, "No commits between base and head; nothing to publish.", ct).ConfigureAwait(false);
            return 0;
        }

        if (!parseResult.GetValue(options.Force))
        {
            await CommandRun.Line(output, "Preview only; nothing was sent. Pass --force to publish.", ct).ConfigureAwait(false);
            return 0;
        }

        return await options.Bearer.Run(
            parseResult,
            environment,
            target.Repository,
            async (client, token) => await Send(new BranchPublisher(client, token, target), (baseId, commits), reader, output, ct).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }

    private static async Task<int> Send(BranchPublisher publisher, (string BaseId, IReadOnlyList<PlannedCommit> Commits) plan, GitCommitReader reader, TextWriter output, CancellationToken ct)
    {
        try
        {
            var published = await publisher.Publish(plan.BaseId, plan.Commits, reader.ReadBlob, ct).ConfigureAwait(false);
            await Report(published, output, ct).ConfigureAwait(false);
            return 0;
        }
        catch (PublishFailedException exception)
        {
            await Report(exception.Published, output, ct).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task Describe(IReadOnlyList<PlannedCommit> commits, TextWriter output, CancellationToken ct)
    {
        foreach (var commit in commits)
        {
            await CommandRun.Line(output, $"commit {Short(commit.Id)} {commit.Headline}", ct).ConfigureAwait(false);
            foreach (var change in commit.Changes)
            {
                await CommandRun.Line(output, (change.IsDeletion ? "  delete " : "  write  ") + change.Path, ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task WarnAboutWorkflows(IReadOnlyList<PlannedCommit> commits, string branch, TextWriter error, CancellationToken ct)
    {
        var workflowCommits = commits.Where(static commit => commit.ChangesWorkflows).ToArray();
        foreach (var commit in workflowCommits)
        {
            await CommandRun.Line(error, $"warning: commit {Short(commit.Id)} changes a file under {PlannedCommit.WorkflowDirectory}; GitHub accepts it only from a token with the workflows permission, which a token that publish mints does not carry. Pass --token-file with a token of workflows=write.", ct).ConfigureAwait(false);
        }

        if (workflowCommits.Length > 0)
        {
            foreach (var commit in workflowCommits.Where(static commit => commit.Changes.Any(static change => !change.Path.StartsWith(BranchCommitAdder.DefaultDirectory, StringComparison.Ordinal))))
            {
                await CommandRun.Line(error, $"commit {Short(commit.Id)} also changes files outside {BranchCommitAdder.DefaultDirectory}; add-commit accepts it only with {AddCommitCommand.AllowOutsideName}", ct).ConfigureAwait(false);
            }

            await CommandRun.Line(error, $"Or leave {(workflowCommits.Length == 1 ? "that commit" : "those commits")} out of the range; once the branch is on the remote, a maintainer adds what was left out with their own git credentials. This command previews that:", ct).ConfigureAwait(false);
            await CommandRun.Line(error, AddCommitCommand.CommandLine(branch, workflowCommits), ct).ConfigureAwait(false);
        }
    }

    private static string Short(string id) => id[..Math.Min(12, id.Length)];

    private static async Task Report(IReadOnlyList<PublishedCommit> published, TextWriter output, CancellationToken ct)
    {
        foreach (var commit in published)
        {
            await CommandRun.Line(output, $"published {commit.LocalId} as {commit.RemoteId}", ct).ConfigureAwait(false);
        }
    }

    private sealed record PublishOptions(RepositoryOption Repository, Option<string> Branch, Option<string> Base, Option<string> Head, BearerOptions Bearer, Option<bool> Force);
}
