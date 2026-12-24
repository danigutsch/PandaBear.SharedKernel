using System.Globalization;
using System.Text;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Adds local commits to a branch that is already on a remote, with plain <c>git</c> and the credentials and signing key
/// of the person who runs it. It is the way for commits that the App may not publish, such as a change of a workflow file.
/// </summary>
/// <param name="directory">The working directory of the repository, whose checkout is never touched.</param>
public sealed class BranchCommitAdder(string directory)
{
    /// <summary>The directory whose files a commit may change without an explicit permission of the caller.</summary>
    public const string DefaultDirectory = ".github/";

    private static readonly TimeSpan InteractiveTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Reads local commits and refuses those that cannot or may not be added. It changes nothing.</summary>
    /// <param name="revisions">The commits, in the order in which they are added.</param>
    /// <param name="allowOutsideDefaultDirectory">Whether a commit may change files outside <see cref="DefaultDirectory"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="revisions"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">
    /// A revision is not a commit, is a merge, a root commit or a commit without file changes, or changes a file that is not allowed.
    /// </exception>
    public async Task<IReadOnlyList<LocalCommit>> Read(IReadOnlyList<string> revisions, bool allowOutsideDefaultDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(revisions);
        var reader = new GitCommitReader(directory);
        var commits = new List<LocalCommit>();
        foreach (var revision in revisions)
        {
            var id = await reader.Resolve(revision, cancellationToken).ConfigureAwait(false);
            var paths = await Paths(directory, ["diff-tree", "--name-only", "-r", "-z", "--no-renames", "--no-relative", "--ignore-submodules=none", "--no-commit-id", id], cancellationToken).ConfigureAwait(false);
            if (paths.Length == 0)
            {
                throw new GitHubAppException($"Commit {id} is a merge, a root commit or a commit without file changes, which cannot be added.");
            }

            if (!allowOutsideDefaultDirectory && Array.Find(paths, static path => !path.StartsWith(DefaultDirectory, StringComparison.Ordinal)) is { } outside)
            {
                throw new GitHubAppException($"Commit {id} changes '{outside}', which is outside {DefaultDirectory}.") { Failure = GitHubAppFailure.InvalidInput };
            }

            commits.Add(new LocalCommit(id, await Text(directory, ["show", "--no-patch", "--no-show-signature", "--format=%s", id], cancellationToken).ConfigureAwait(false), paths));
        }

        return commits;
    }

    /// <summary>
    /// Fetches the branch, cherry-picks the commits onto its tip in a temporary worktree, removes the worktree and pushes
    /// the result. The push is never forced, so a branch that moved after the fetch refuses it. Renames are not followed:
    /// a change of a file that the branch renamed is a conflict, so a commit never changes a path that it does not name.
    /// Hooks run from the hooks directory of the repository's own checkout, never from the files of the remote branch.
    /// </summary>
    /// <param name="remote">The name of the remote.</param>
    /// <param name="branch">The branch, which must exist on the remote.</param>
    /// <param name="commits">The commits that <see cref="Read"/> returned, at least one.</param>
    /// <param name="cancellationToken">Cancels the run. The worktree is removed even then.</param>
    /// <returns>The ids of the commits on the remote branch, in the order of <paramref name="commits"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="commits"/> is empty.</exception>
    /// <exception cref="GitHubAppException">A name is outside the rules, the branch is not on the remote, a commit does not apply, or the push is refused.</exception>
    public async Task<IReadOnlyList<string>> Add(string remote, string branch, IReadOnlyList<LocalCommit> commits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(remote);
        ArgumentNullException.ThrowIfNull(branch);
        ArgumentNullException.ThrowIfNull(commits);
        ArgumentOutOfRangeException.ThrowIfZero(commits.Count, nameof(commits));
        if (!BranchTarget.IsBranch(remote) || !BranchTarget.IsBranch(branch))
        {
            throw new GitHubAppException("The remote and the branch must be plain names of letters, digits, '-', '.', '_', and '/'.") { Failure = GitHubAppFailure.InvalidInput };
        }

        var tracking = $"refs/remotes/{remote}/{branch}";
        _ = await GitProcess.Run(directory, ["fetch", "--quiet", "--no-tags", remote, $"+refs/heads/{branch}:{tracking}"], InteractiveTimeout, cancellationToken).ConfigureAwait(false);
        var tip = await new GitCommitReader(directory).Resolve(tracking, cancellationToken).ConfigureAwait(false);
        var added = await Apply(tip, $"{remote}/{branch}", commits, cancellationToken).ConfigureAwait(false);
        _ = await GitProcess.Run(directory, ["push", "--quiet", "--no-follow-tags", remote, $"{added[^1]}:refs/heads/{branch}"], InteractiveTimeout, cancellationToken).ConfigureAwait(false);
        return added;
    }

    /// <summary>Describes the signature of a commit as the local <c>git</c> configuration judges it.</summary>
    /// <param name="commitId">The commit id.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="commitId"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">The commit does not exist.</exception>
    public async Task<string> ReadSignature(string commitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commitId);
        var commit = await Text(directory, ["cat-file", "commit", commitId], cancellationToken).ConfigureAwait(false);
        var headers = commit.Split("\n\n", 2)[0];
        if (!headers.Contains("\ngpgsig", StringComparison.Ordinal))
        {
            return "none";
        }

        var fields = await Text(directory, ["show", "--no-patch", "--no-show-signature", "--format=%G?%n%GS", "--end-of-options", commitId], cancellationToken).ConfigureAwait(false);
        var signer = fields.Length > 2 ? ", by " + fields[2..] : string.Empty;
        return fields[..1] switch
        {
            "G" => "good" + signer,
            "U" => "good, of unknown validity" + signer,
            "B" => "bad" + signer,
            "X" or "Y" => "expired" + signer,
            "R" => "made by a revoked key" + signer,
            _ => "present, but this machine cannot verify it",
        };
    }

    private static async Task<string> Text(string workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var output = await GitProcess.Run(workingDirectory, arguments, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(output).Trim();
    }

    private static async Task<string[]> Paths(string workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var output = await GitProcess.Run(workingDirectory, arguments, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(output).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private async Task<List<string>> Apply(string tip, string target, IReadOnlyList<LocalCommit> commits, CancellationToken cancellationToken)
    {
        var hooks = await OwnHooks(cancellationToken).ConfigureAwait(false);
        var worktree = Directory.CreateTempSubdirectory("github-app-add-commit-").FullName;
        var created = false;
        try
        {
            _ = await GitProcess.Run(directory, [.. hooks, "worktree", "add", "--quiet", "--detach", worktree, tip], InteractiveTimeout, cancellationToken).ConfigureAwait(false);
            created = true;
            var added = new List<string>();
            foreach (var commit in commits)
            {
                await CherryPick(worktree, hooks, target, commit.Id, cancellationToken).ConfigureAwait(false);
                added.Add(await new GitCommitReader(worktree).Resolve("HEAD", cancellationToken).ConfigureAwait(false));
            }

            return added;
        }
        finally
        {
            await RemoveWorktree(worktree, created).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Returns the <c>git</c> options that pin the hooks directory to the one of the repository's own checkout. A relative
    /// <c>core.hooksPath</c> otherwise resolves inside the temporary worktree, whose files come from the remote branch.
    /// </summary>
    private async Task<string[]> OwnHooks(CancellationToken cancellationToken)
    {
        var hooks = await Text(directory, ["rev-parse", "--git-path", "hooks"], cancellationToken).ConfigureAwait(false);
        return ["-c", "core.hooksPath=" + Path.GetFullPath(hooks, Path.GetFullPath(directory))];
    }

    private static async Task CherryPick(string worktree, string[] hooks, string target, string commitId, CancellationToken cancellationToken)
    {
        try
        {
            _ = await GitProcess.Run(worktree, [.. hooks, "cherry-pick", "--strategy-option=no-renames", commitId], InteractiveTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubAppException exception)
        {
            var conflicts = await Paths(worktree, ["diff", "--name-only", "--diff-filter=U", "-z"], cancellationToken).ConfigureAwait(false);
            if (conflicts.Length == 0)
            {
                throw;
            }

            throw new GitHubAppException(string.Create(CultureInfo.InvariantCulture, $"Commit {commitId} conflicts with {target} in '{string.Join("', '", conflicts)}'. Nothing was pushed."), exception);
        }
    }

    /// <summary>
    /// Deletes the directory before its registration, because <c>git</c> refuses to remove a worktree that a stopped
    /// <c>worktree add</c> left incomplete but accepts one whose directory is gone.
    /// </summary>
    private async Task RemoveWorktree(string worktree, bool created)
    {
        if (Directory.Exists(worktree))
        {
            Directory.Delete(worktree, recursive: true);
        }

        try
        {
            _ = await GitProcess.Run(directory, ["worktree", "remove", "--force", "--force", worktree], CancellationToken.None).ConfigureAwait(false);
        }
        catch (GitHubAppException) when (!created)
        {
            // WHY: A failed `git worktree add` usually removes its own registration, so there is nothing left to remove.
        }
    }
}
