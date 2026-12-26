using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Forge;

/// <summary>
/// Runs <c>git</c> in a clone and its worktrees as <see cref="GitStartInfo"/> describes it: from an absolute <c>PATH</c>
/// directory, without a prompt, and with the configuration of the account, so commits are signed as the account signs them.
/// </summary>
/// <param name="root">A directory of the clone.</param>
/// <param name="resolver">Finds the <c>git</c> executable.</param>
internal sealed class GitClone(string root, IExecutableResolver resolver)
{
    /// <summary>The time limit of a call that stays on the machine.</summary>
    public static readonly TimeSpan Local = TimeSpan.FromMinutes(2);

    /// <summary>The time limit of a call that talks to the remote.</summary>
    public static readonly TimeSpan Network = TimeSpan.FromMinutes(45);

    // WHY: no hook and no file system monitor. A clone may take its hooks from a tracked directory, and the worktrees here
    // hold the commits of pull requests, so a hook would run code that a pull request brought, with the signing key in reach.
    private static readonly string[] Hardening = ["-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=false"];

    /// <summary>Gets the directory of the clone that calls run in by default.</summary>
    public string Root { get; } = Path.GetFullPath(root);

    /// <summary>Runs <c>git</c> in <paramref name="directory"/> and returns the result whatever the exit code is.</summary>
    /// <exception cref="GitCommandException"><c>git</c> cannot be found or started, or runs longer than <paramref name="timeout"/>.</exception>
    public async Task<GitOutput> Try(string directory, TimeSpan timeout, CancellationToken cancellationToken, params string[] arguments)
    {
        try
        {
            var output = await new BoundedProcessRunner(timeout)
                .Run(GitStartInfo.Create(directory, [.. Hardening, .. arguments], resolver), forward: null, cancellationToken).ConfigureAwait(false);
            return new GitOutput(output.ExitCode, output.StandardOutput.Trim(), output.StandardError.Trim());
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new GitCommandException($"git {arguments[0]} could not run: {exception.Message}", exception);
        }
    }

    /// <summary>Runs <c>git</c> in <paramref name="directory"/> and returns its standard output.</summary>
    /// <exception cref="GitCommandException"><c>git</c> cannot run or exits with a failure.</exception>
    public async Task<string> Run(string directory, TimeSpan timeout, CancellationToken cancellationToken, params string[] arguments)
    {
        var output = await Try(directory, timeout, cancellationToken, arguments).ConfigureAwait(false);
        return output.ExitCode == 0
            ? output.Output
            : throw new GitCommandException(string.Create(CultureInfo.InvariantCulture, $"git {arguments[0]} failed with exit code {output.ExitCode}: {output.Tail}"));
    }

    /// <summary>Returns the directory that every worktree of the clone shares, where the train keeps its lock.</summary>
    /// <exception cref="GitCommandException"><see cref="Root"/> is not inside a Git repository.</exception>
    public async Task<string> CommonDirectory(CancellationToken cancellationToken) =>
        Path.GetFullPath(await Run(Root, Local, cancellationToken, "rev-parse", "--git-common-dir").ConfigureAwait(false), Root);

    /// <summary>Lists the worktrees of the clone with the commit and the branch that each is on.</summary>
    /// <exception cref="GitCommandException"><c>git</c> fails.</exception>
    public async Task<IReadOnlyList<(string Path, string Head, string? Branch)>> Worktrees(CancellationToken cancellationToken)
    {
        const string BranchPrefix = "branch refs/heads/";
        List<(string Path, string Head, string? Branch)> found = [];
        var listing = await Run(Root, Local, cancellationToken, "worktree", "list", "--porcelain").ConfigureAwait(false);
        foreach (var line in listing.Split('\n'))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal))
            {
                found.Add((line["worktree ".Length..], string.Empty, null));
            }
            else if (found.Count > 0 && line.StartsWith("HEAD ", StringComparison.Ordinal))
            {
                found[^1] = found[^1] with { Head = line["HEAD ".Length..] };
            }
            else if (found.Count > 0 && line.StartsWith(BranchPrefix, StringComparison.Ordinal))
            {
                found[^1] = found[^1] with { Branch = line[BranchPrefix.Length..] };
            }
        }

        return found;
    }

    /// <summary>
    /// Returns the signature state of every commit of <paramref name="range"/> that is not good: empty when each is <c>G</c>
    /// (good) or <c>U</c> (good, with a key of unknown trust).
    /// </summary>
    /// <exception cref="GitCommandException"><c>git</c> fails.</exception>
    public async Task<IReadOnlyList<string>> UnsignedCommits(string directory, string range, CancellationToken cancellationToken)
    {
        var log = await Run(directory, Local, cancellationToken, "log", "--format=%G? %h", range).ConfigureAwait(false);
        return [.. log.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(static line => line[0] is not ('G' or 'U'))];
    }
}
