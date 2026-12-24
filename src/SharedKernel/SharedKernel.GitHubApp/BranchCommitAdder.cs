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

    private const int MergeConflict = 1;
    private const int UsageError = 129;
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
            var diff = await GitProcess.Run(directory, ["diff-tree", "--name-only", "-r", "-z", "--no-renames", "--no-relative", "--ignore-submodules=none", "--no-commit-id", id], cancellationToken).ConfigureAwait(false);
            var paths = Names(diff);
            if (paths.Length == 0)
            {
                throw new GitHubAppException($"Commit {id} is a merge, a root commit or a commit without file changes, which cannot be added.");
            }

            if (!allowOutsideDefaultDirectory && Array.Find(paths, static path => !path.StartsWith(DefaultDirectory, StringComparison.Ordinal)) is { } outside)
            {
                throw new GitHubAppException($"Commit {id} changes '{outside}', which is outside {DefaultDirectory}.") { Failure = GitHubAppFailure.InvalidInput };
            }

            commits.Add(new LocalCommit(id, await Text(["show", "--no-patch", "--no-show-signature", "--format=%s", id], cancellationToken).ConfigureAwait(false), paths));
        }

        return commits;
    }

    /// <summary>
    /// Fetches the branch, makes each commit again on top of its tip, and pushes the result. The branch is never checked
    /// out: <c>git merge-tree</c> computes the files and <c>git commit-tree</c> makes the commit, so no hook, filter, merge
    /// driver or file system monitor that the branch holds runs, and the checkout stays as it is. A commit keeps its author,
    /// author date and message; the caller is the committer and signs when <c>commit.gpgSign</c> is set. Renames are not
    /// followed: a change of a file that the branch renamed is a conflict, so a commit never changes a path that it does not name.
    /// </summary>
    /// <remarks>
    /// The push names the fetched tip with <c>--force-with-lease</c>, although the new commits descend from that tip and so
    /// never overwrite a commit of the branch. A plain push also succeeds when the branch was deleted or moved back after
    /// the fetch, and then restores what was removed; with the lease, a branch that is not at the fetched tip refuses the push.
    /// </remarks>
    /// <param name="remote">The name of the remote.</param>
    /// <param name="branch">The branch, which must exist on the remote.</param>
    /// <param name="commits">The commits that <see cref="Read"/> returned, at least one.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The ids of the commits on the remote branch, in the order of <paramref name="commits"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="commits"/> is empty.</exception>
    /// <exception cref="GitHubAppException">
    /// A name or a commit id is outside the rules, the branch is not on the remote, a commit conflicts with the branch or
    /// changes nothing on it, <c>git</c> is older than 2.43, or the push is refused.
    /// </exception>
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

        foreach (var commit in commits)
        {
            RequireFullId(commit.Id);
        }

        var tracking = $"refs/remotes/{remote}/{branch}";
        _ = await GitProcess.Run(directory, ["fetch", "--quiet", "--no-tags", "--no-recurse-submodules", remote, $"+refs/heads/{branch}:{tracking}"], InteractiveTimeout, cancellationToken).ConfigureAwait(false);
        var fetched = await new GitCommitReader(directory).Resolve(tracking, cancellationToken).ConfigureAwait(false);
        var sign = await Text(["config", "--type=bool", "--default=false", "--get", "commit.gpgSign"], cancellationToken).ConfigureAwait(false) == "true";
        var added = new List<string>();
        foreach (var commit in commits)
        {
            var tip = added.LastOrDefault(fetched);
            var tree = await Merge(tip, commit.Id, $"{remote}/{branch}", cancellationToken).ConfigureAwait(false);
            added.Add(await CreateCommit(tree, tip, commit.Id, sign, cancellationToken).ConfigureAwait(false));
        }

        _ = await GitProcess.Run(
            directory,
            ["push", "--quiet", "--no-follow-tags", "--no-recurse-submodules", $"--force-with-lease=refs/heads/{branch}:{fetched}", remote, $"{added[^1]}:refs/heads/{branch}"],
            InteractiveTimeout,
            cancellationToken).ConfigureAwait(false);
        return added;
    }

    /// <summary>Describes the signature of a commit as the local <c>git</c> configuration judges it.</summary>
    /// <param name="commitId">The full commit id.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="commitId"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException"><paramref name="commitId"/> is not a full id, the commit does not exist, or <c>git</c> failed.</exception>
    public async Task<string> ReadSignature(string commitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commitId);
        RequireFullId(commitId);
        var commit = await Text(["cat-file", "commit", commitId], cancellationToken).ConfigureAwait(false);
        var headers = commit.Split("\n\n", 2)[0];
        if (!headers.Contains("\ngpgsig", StringComparison.Ordinal))
        {
            return "none";
        }

        var fields = await Text(["show", "--no-patch", "--no-show-signature", "--format=%G?%n%GS", commitId], cancellationToken).ConfigureAwait(false);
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

    private static void RequireFullId(string id)
    {
        if (id.Length is not (40 or 64) || !id.All(char.IsAsciiHexDigit))
        {
            throw new GitHubAppException($"'{id}' is not a full commit id.") { Failure = GitHubAppFailure.InvalidInput };
        }
    }

    private static string[] Names(ReadOnlySpan<byte> output) => Encoding.UTF8.GetString(output).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    private async Task<string> Text(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var output = await GitProcess.Run(directory, arguments, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(output).Trim();
    }

    /// <summary>
    /// Returns the tree of <paramref name="tip"/> with the changes of the commit. Renormalizing is off because
    /// <c>merge.renormalize</c> makes <c>git</c> choose filters and merge drivers by the <c>.gitattributes</c> of the branch.
    /// </summary>
    private async Task<string> Merge(string tip, string commitId, string target, CancellationToken cancellationToken)
    {
        string[] arguments = ["merge-tree", "--write-tree", "-z", "--name-only", "--no-messages", "-Xno-renames", "-Xno-renormalize", $"--merge-base={commitId}^", tip, commitId];
        var output = await GitProcess.Capture(directory, arguments, ReadOnlyMemory<byte>.Empty, [], InteractiveTimeout, cancellationToken).ConfigureAwait(false);
        var names = Names(output.StandardOutput.Span);
        switch (output.ExitCode)
        {
            case 0:
                break;
            case MergeConflict when names.Length > 1:
                throw new GitHubAppException($"Commit {commitId} conflicts with {target} in '{string.Join("', '", names[1..])}'. Nothing was pushed.");
            case UsageError:
                throw new GitHubAppException("The installed git does not know the options of merge-tree that add-commit uses; git 2.43 or later is needed. Nothing was pushed.");
            default:
                throw GitProcess.Failure(arguments, output);
        }

        var tree = names[0];
        return tree == await Text(["rev-parse", "--verify", tip + "^{tree}"], cancellationToken).ConfigureAwait(false)
            ? throw new GitHubAppException($"The branch already has the changes of commit {commitId}. Nothing was pushed.")
            : tree;
    }

    private async Task<string> CreateCommit(string tree, string parent, string commitId, bool sign, CancellationToken cancellationToken)
    {
        string[] show = ["show", "--no-patch", "--no-show-signature", "--encoding=UTF-8", "--date=raw"];
        var identity = await GitProcess.Run(directory, [.. show, "--format=%an%n%ae%n%ad", commitId], cancellationToken).ConfigureAwait(false);
        var author = Encoding.UTF8.GetString(identity).Split('\n');
        var message = await GitProcess.Run(directory, [.. show, "--format=format:%B", commitId], cancellationToken).ConfigureAwait(false);
        string[] arguments = ["commit-tree", .. sign ? ["-S"] : Array.Empty<string>(), "-p", parent, "-F", "-", tree];
        (string, string)[] variables =
        [
            ("GIT_AUTHOR_NAME", author[0]),
            ("GIT_AUTHOR_EMAIL", author[1]),
            ("GIT_AUTHOR_DATE", "@" + author[2]),
            ("GIT_CONFIG_COUNT", "1"),
            ("GIT_CONFIG_KEY_0", "i18n.commitEncoding"),
            ("GIT_CONFIG_VALUE_0", "UTF-8"),
        ];
        var output = await GitProcess.Capture(directory, arguments, message, variables, InteractiveTimeout, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0 ? Encoding.UTF8.GetString(output.StandardOutput.Span).Trim() : throw GitProcess.Failure(arguments, output);
    }
}
