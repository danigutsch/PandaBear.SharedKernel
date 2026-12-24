using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>add-commit</c> command: adds local commits to a published branch with the maintainer's own credentials and signing key.</summary>
internal static class AddCommitCommand
{
    private const string AllowOutsideName = "--allow-outside-github";

    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var branch = new Option<string>("--branch") { Description = "The branch to add to. It must exist on the remote.", HelpName = "name", Required = true };
        var commits = new Option<string[]>("--commit") { Description = "A local commit to add. Repeat the option for each commit, in the order to add them.", HelpName = "ref", Required = true, Arity = ArgumentArity.OneOrMore };
        var remote = new Option<string>("--remote") { Description = "The git remote that has the branch.", HelpName = "name", DefaultValueFactory = static _ => "origin" };
        var allowOutside = new Option<bool>(AllowOutsideName) { Description = $"Accept a commit that changes files outside {BranchCommitAdder.DefaultDirectory}." };
        var force = new Option<bool>("--force") { Description = "Push the commits. Without it, add-commit only previews. The push itself is never forced." };
        var command = new Command("add-commit", "Add local commits to a branch that is already on the remote, with your own git credentials and signing key instead of the App. A preview unless --force is given.")
        {
            branch, commits, remote, allowOutside, force,
        };
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(parseResult, environment, new AddCommitOptions(branch, commits, remote, allowOutside, force), output, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    /// <summary>Returns the command line that adds <paramref name="commits"/> to <paramref name="branch"/>.</summary>
    internal static string CommandLine(string branch, IReadOnlyList<PlannedCommit> commits)
    {
        var outside = commits.SelectMany(static commit => commit.Changes).Any(static change => !change.Path.StartsWith(BranchCommitAdder.DefaultDirectory, StringComparison.Ordinal));
        return $"dotnet github-app add-commit --branch {branch}{string.Concat(commits.Select(static commit => " --commit " + commit.Id))}{(outside ? " " + AllowOutsideName : string.Empty)} --force";
    }

    private static async Task<int> Run(ParseResult parseResult, GitHubAppEnvironment environment, AddCommitOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        var adder = new BranchCommitAdder(environment.WorkingDirectory);
        var commits = await Read(adder, parseResult.GetRequiredValue(options.Commits), parseResult.GetValue(options.AllowOutside), cancellationToken).ConfigureAwait(false);
        foreach (var commit in commits)
        {
            await CommandRun.Line(output, $"commit {commit.Id[..12]} {commit.Headline}", cancellationToken).ConfigureAwait(false);
            foreach (var path in commit.Paths)
            {
                await CommandRun.Line(output, "  " + path, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!parseResult.GetValue(options.Force))
        {
            await CommandRun.Line(output, "Preview only; nothing was fetched or pushed. Pass --force to add.", cancellationToken).ConfigureAwait(false);
            return 0;
        }

        var added = await adder.Add(parseResult.GetRequiredValue(options.Remote), parseResult.GetRequiredValue(options.Branch), commits, cancellationToken).ConfigureAwait(false);
        foreach (var (commit, id) in commits.Zip(added))
        {
            await CommandRun.Line(output, $"added {commit.Id} as {id}", cancellationToken).ConfigureAwait(false);
            await CommandRun.Line(output, "  signature: " + await adder.ReadSignature(id, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task<IReadOnlyList<LocalCommit>> Read(BranchCommitAdder adder, string[] revisions, bool allowOutside, CancellationToken cancellationToken)
    {
        try
        {
            return await adder.Read(revisions, allowOutside, cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubAppException exception) when (exception.Failure == GitHubAppFailure.InvalidInput)
        {
            throw CommandRun.Invalid($"{exception.Message} Pass {AllowOutsideName} to accept it.");
        }
    }

    private sealed record AddCommitOptions(Option<string> Branch, Option<string[]> Commits, Option<string> Remote, Option<bool> AllowOutside, Option<bool> Force);
}
