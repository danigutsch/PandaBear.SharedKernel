using System.CommandLine;
using SharedKernel.Forge;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>merge</c> command: merges one published branch into another through the merges endpoint, so that GitHub makes and signs the merge commit.</summary>
internal static class MergeCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var repository = new RepositoryOption("The GitHub repository that holds both branches.");
        repository.Aliases.Add("--repo");
        repository.Required = true;
        var branch = new Option<string>("--branch") { Description = "The remote branch that receives the merge.", HelpName = "name", Required = true };
        var from = new Option<string>("--from") { Description = "The remote branch to merge into it.", HelpName = "name", Required = true };
        var remote = new Option<string>("--remote") { Description = "The git remote whose fetched branches the command reads the two tips from.", HelpName = "name", DefaultValueFactory = static _ => "origin" };
        var directory = new DirectoryOption(hasAlternative: true);
        var tokenFile = new TokenFileOption();
        var force = new Option<bool>("--force") { Description = "Send the merge. Without it, merge only previews." };
        var command = new Command("merge", "Merge a remote branch into another one without a conflict, as a merge commit that GitHub makes and signs, so that the branch moves forward without a forced update. A preview unless --force is given.")
        {
            repository, branch, from, remote, directory, tokenFile, force,
        };
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(parseResult, environment, new MergeOptions(repository, branch, from, remote, new BearerOptions(directory, tokenFile), force), output, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(ParseResult parseResult, GitHubAppEnvironment environment, MergeOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        options.Bearer.RequireSource(parseResult, environment);
        var target = BranchTarget.Create(parseResult.GetRequiredValue(options.Repository), parseResult.GetRequiredValue(options.Branch));
        var from = BranchTarget.Create(target.Repository, parseResult.GetRequiredValue(options.From)).Branch;
        var remote = BranchTarget.Create(target.Repository, parseResult.GetRequiredValue(options.Remote)).Branch;
        var reader = new GitCommitReader(environment.WorkingDirectory);
        var branchTip = await reader.Resolve($"refs/remotes/{remote}/{target.Branch}", cancellationToken).ConfigureAwait(false);
        var fromTip = await reader.Resolve($"refs/remotes/{remote}/{from}", cancellationToken).ConfigureAwait(false);
        if (await reader.IsAncestor(fromTip, branchTip, cancellationToken).ConfigureAwait(false))
        {
            var nothing = $"Nothing to merge: {target.Branch} at {Short(branchTip)} already holds {from} at {Short(fromTip)}";
            if (!parseResult.GetValue(options.Force))
            {
                await CommandRun.Line(output, nothing + ", judged from the fetched branches. Pass --force to confirm both tips on the remote.", cancellationToken).ConfigureAwait(false);
                return 0;
            }

            return await options.Bearer.Run(
                parseResult,
                environment,
                target.Repository,
                async (client, token) =>
                {
                    await new BranchMerger(client, token, target).RequireTips(from, branchTip, fromTip, cancellationToken).ConfigureAwait(false);
                    await CommandRun.Line(output, nothing + ".", cancellationToken).ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        var tree = await reader.MergeTree(branchTip, fromTip, cancellationToken).ConfigureAwait(false)
            ?? throw new GitHubAppException($"Merging {from} at {Short(fromTip)} into {target.Branch} at {Short(branchTip)} has a conflict, and this command resolves none.");
        await CommandRun.Line(output, $"merge {from} at {Short(fromTip)} into {target.Branch} at {Short(branchTip)}, tree {Short(tree)}", cancellationToken).ConfigureAwait(false);
        if (!parseResult.GetValue(options.Force))
        {
            await CommandRun.Line(output, "Preview only; nothing was sent. Pass --force to merge.", cancellationToken).ConfigureAwait(false);
            return 0;
        }

        return await options.Bearer.Run(
            parseResult,
            environment,
            target.Repository,
            async (client, token) => await Send(new BranchMerger(client, token, target), (from, branchTip, fromTip, tree), output, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> Send(BranchMerger merger, (string From, string BranchTip, string FromTip, string Tree) plan, TextWriter output, CancellationToken cancellationToken)
    {
        var merged = await merger.Merge(plan.From, plan.BranchTip, plan.FromTip, cancellationToken).ConfigureAwait(false)
            ?? throw new GitHubAppException($"GitHub reports nothing to merge, so the branch {merger.Branch} moved after it was read. Fetch and run the command again.");

        if (merged.TreeId != plan.Tree)
        {
            throw new GitHubAppException($"The merge commit {merged.Id} is on the branch with the tree {merged.TreeId}, which is not the tree {plan.Tree} of the local merge. Inspect the branch before using it.");
        }

        if (!merged.Verified)
        {
            throw new GitHubAppException($"The merge commit {merged.Id} is on the branch, and GitHub does not report it as verified.");
        }

        await CommandRun.Line(output, $"merged as {merged.Id}, verified, tree {merged.TreeId}", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static string Short(string id) => id[..Math.Min(12, id.Length)];

    private sealed record MergeOptions(RepositoryOption Repository, Option<string> Branch, Option<string> From, Option<string> Remote, BearerOptions Bearer, Option<bool> Force);
}
