using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>verify-live</c> command: proves against GitHub that the App's commits are verified.</summary>
internal static class VerifyLiveCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var repository = new RepositoryOption("The GitHub repository that the App is installed on.");
        repository.Aliases.Add("--repo");
        repository.Required = true;
        var directory = new DirectoryOption();
        var tokenFile = new TokenFileOption();
        var keep = new Option<bool>("--keep") { Description = "Leave the scratch branches in place instead of deleting them." };
        var force = new Option<bool>("--force") { Description = "Write to the remote. Without it, verify-live only previews." };
        var command = new Command("verify-live", "Publish two scratch commits (an addition with a Co-authored-by trailer, then a rename), merge a second scratch branch into them, read back the signature, author, and committer of each commit, and delete the scratch branches. Exits 1 unless all three are verified. A preview unless --force is given.")
        {
            repository, directory, tokenFile, keep, force,
        };
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(parseResult, environment, new VerifyOptions(repository, new BearerOptions(directory, tokenFile), keep, force), output, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(ParseResult parseResult, GitHubAppEnvironment environment, VerifyOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        _ = options.Bearer.TokenFilePath(parseResult, environment);
        var repository = parseResult.GetRequiredValue(options.Repository);
        var keep = parseResult.GetValue(options.Keep);
        var now = environment.Time.GetUtcNow();
        var branch = LiveVerifier.BranchName(now);
        await CommandRun.Line(output, $"would create {branch} in {repository}, publish two commits, merge the second scratch branch {LiveVerifier.SideBranchName(now)} into it, read back the signatures, and " + (keep ? "keep the branches" : "delete the branches"), cancellationToken).ConfigureAwait(false);
        if (!parseResult.GetValue(options.Force))
        {
            await CommandRun.Line(output, "Preview only; nothing was sent. Pass --force to run.", cancellationToken).ConfigureAwait(false);
            return 0;
        }

        return await options.Bearer.Run(
            parseResult,
            environment,
            repository,
            async (client, token) =>
            {
                var result = await new LiveVerifier(client, token, repository).Run(environment.Time.GetUtcNow(), keep, cancellationToken).ConfigureAwait(false);
                return await Report(result, output, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> Report(LiveVerification result, TextWriter output, CancellationToken cancellationToken)
    {
        foreach (var facts in result.Commits)
        {
            await CommandRun.Line(output, $"commit {facts.Oid}: signature={facts.SignatureState} valid={facts.IsValid} signedByGitHub={facts.SignedByGitHub} signer={facts.Signer ?? "none"} author={facts.AuthorLogin ?? "none"} committer={facts.CommitterName} <{facts.CommitterEmail}>", cancellationToken).ConfigureAwait(false);
            await CommandRun.Line(output, $"commit {facts.Oid}: Co-authored-by trailer in the author list: {(facts.CoAuthorListed ? "yes" : "no")} (information only)", cancellationToken).ConfigureAwait(false);
        }

        foreach (var branch in new[] { result.Branch, result.SideBranch }.OfType<string>())
        {
            await CommandRun.Line(output, (result.BranchKept ? "branch kept: " : "branch deleted: ") + branch, cancellationToken).ConfigureAwait(false);
        }
        foreach (var difference in result.Differences)
        {
            await CommandRun.Line(output, "differs: " + difference, cancellationToken).ConfigureAwait(false);
        }

        await CommandRun.Line(output, result.Passed ? "Verified: the two commits and the merge commit are signed by GitHub with the App as author and GitHub as committer." : "Not verified.", cancellationToken).ConfigureAwait(false);
        return result.Passed ? 0 : ToolExitCodes.Failed;
    }

    private sealed record VerifyOptions(RepositoryOption Repository, BearerOptions Bearer, Option<bool> Keep, Option<bool> Force);
}
