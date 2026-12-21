using System.Text.RegularExpressions;

namespace SharedKernel.Repositories;

/// <summary>A Git repository for work of which the files cannot be trusted, such as that of a coding agent.</summary>
/// <remarks>
/// <para>
/// Its data is outside of the directories with the files, so nobody who can change the files can add hooks or settings that Git would run.
/// Directories with a <c>.git</c> entry are refused for the same reason. Settings and credentials of the machine are not used.
/// </para>
/// <para>
/// A commit with a submodule and a file whose name is not valid UTF-8 are refused. A Git LFS file is its pointer. Use a repository for one
/// operation at a time.
/// </para>
/// </remarks>
public sealed partial class IsolatedGitRepository
{
    private readonly IsolatedGit _git;

    /// <summary>Uses the repository data in a directory, which the first request to a server creates.</summary>
    /// <param name="directory">The directory for the repository data. Whoever changes the files must not reach it.</param>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is empty or not absolute.</exception>
    public IsolatedGitRepository(string directory)
    {
        RequireAbsolute(directory);
        _git = new IsolatedGit(directory);
    }

    /// <summary>Asks a server for the name of its default branch.</summary>
    /// <param name="remote">The repository on the server.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The name, such as <c>main</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="remote"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The server refuses, or the repository has no default branch.</exception>
    /// <exception cref="TimeoutException">The server does not answer in time.</exception>
    public async Task<string> DefaultBranch(GitRemote remote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(remote);
        var answer = await _git.Ask(remote, "Git could not read the default branch", ["ls-remote", "--symref", "--", remote.Address.AbsoluteUri, "HEAD"], cancellationToken).ConfigureAwait(false);
        var match = DefaultBranchLine().Match(answer);
        return match.Success ? match.Groups[1].Value : throw new InvalidOperationException("The repository has no default branch.");
    }

    /// <summary>Asks a server for the commit of a branch.</summary>
    /// <param name="remote">The repository on the server.</param>
    /// <param name="branch">The branch.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The commit, or <see langword="null"/> when there is no such branch.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="remote"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="branch"/> is not the name of a branch.</exception>
    /// <exception cref="InvalidOperationException">The server refuses.</exception>
    /// <exception cref="TimeoutException">The server does not answer in time.</exception>
    public async Task<string?> FindBranch(GitRemote remote, string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(remote);
        var reference = await Reference(branch, cancellationToken).ConfigureAwait(false);
        var answer = await _git.Ask(remote, "Git could not read the branches", ["ls-remote", "--refs", "--", remote.Address.AbsoluteUri, reference], cancellationToken).ConfigureAwait(false);

        // WHY: The server matches the end of the name too, such as "other/refs/heads/main".
        return answer.Split('\n').Select(static line => line.Split('\t')).Where(line => line.Length == 2 && line[1] == reference).Select(static line => line[0]).FirstOrDefault();
    }

    /// <summary>Downloads the latest commit of a branch, without its history.</summary>
    /// <param name="remote">The repository on the server.</param>
    /// <param name="branch">The branch.</param>
    /// <param name="cancellationToken">The token that cancels the download.</param>
    /// <returns>The commit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="remote"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="branch"/> is not the name of a branch.</exception>
    /// <exception cref="InvalidOperationException">The server refuses, or has no such branch.</exception>
    /// <exception cref="TimeoutException">The server does not answer in time.</exception>
    public async Task<string> Fetch(GitRemote remote, string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(remote);
        var reference = await Reference(branch, cancellationToken).ConfigureAwait(false);
        await _git.Ask(remote, "Git could not download the branch", ["fetch", "--quiet", "--no-tags", "--depth=1", "--", remote.Address.AbsoluteUri, $"+{reference}:refs/fetched"], cancellationToken).ConfigureAwait(false);
        return await _git.Read("Git could not read the branch", null, ["rev-parse", "--verify", "refs/fetched^{commit}"], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Changes the files in a directory from one commit to another. Files that are in neither commit stay, such as the output of a build.</summary>
    /// <param name="directory">The directory.</param>
    /// <param name="from">The commit that the directory has the files of, or <see langword="null"/> for an empty directory. Other changes to these files are lost.</param>
    /// <param name="to">The commit to change to.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is not absolute, or a commit is not a full commit name.</exception>
    /// <exception cref="InvalidOperationException">Git fails, the commit or the directory has something that is not supported, or a file cannot be removed.</exception>
    /// <exception cref="TimeoutException">Git does not finish in time.</exception>
    public async Task Switch(string directory, string? from, string to, CancellationToken cancellationToken)
    {
        RequireAbsolute(directory);
        RequireCommit(to);
        NestedRepositories.Refuse(directory);
        using var files = new IsolatedGitFiles(_git, directory);
        if (from is not null)
        {
            RequireCommit(from);
        }

        // WHY: Loading the target first checks it before any file changes.
        await files.Load(to, cancellationToken).ConfigureAwait(false);
        if (from is not null)
        {
            await files.Load(from, cancellationToken).ConfigureAwait(false);
        }

        await files.Write(to, to, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Commits the files in a directory. Files that Git ignores are left out and stay in the directory, also those that a new ignore file names.</summary>
    /// <remarks>The attributes of the parent decide how files are read, such as their line endings. New ones count from the next commit on.</remarks>
    /// <param name="directory">The directory.</param>
    /// <param name="parent">The commit to build on.</param>
    /// <param name="message">The commit message.</param>
    /// <param name="author">Who the commit names as author and committer.</param>
    /// <param name="canChange">Returns whether the file with a path, relative to the directory and with <c>/</c> separators, may differ from the parent. Others are put back.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The commit, and the files that were put back.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is not absolute, or <paramref name="parent"/> is not a full commit name.</exception>
    /// <exception cref="InvalidOperationException">Git fails, the commit or the directory has something that is not supported, or a file cannot be put back.</exception>
    /// <exception cref="TimeoutException">Git does not finish in time.</exception>
    public async Task<GitCommitResult> Commit(string directory, string parent, string message, GitAuthor author, Func<string, bool> canChange, CancellationToken cancellationToken)
    {
        RequireAbsolute(directory);
        RequireCommit(parent);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(canChange);
        NestedRepositories.Refuse(directory);
        using var files = new IsolatedGitFiles(_git, directory);
        await files.Load(parent, cancellationToken).ConfigureAwait(false);
        var (tree, putBack) = await files.Record(parent, canChange, cancellationToken).ConfigureAwait(false);
        if (tree == await _git.Read("Git could not read the commit", null, ["rev-parse", "--verify", parent + "^{tree}"], cancellationToken).ConfigureAwait(false))
        {
            return new GitCommitResult(parent, putBack);
        }

        var commit = await _git.Commit(tree, parent, message, author, cancellationToken).ConfigureAwait(false);
        return new GitCommitResult(commit, putBack);
    }

    /// <summary>Lists the files that differ between two commits.</summary>
    /// <param name="from">The older commit.</param>
    /// <param name="to">The newer commit.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The files, ordered by path.</returns>
    /// <exception cref="ArgumentException">A commit is not a full commit name.</exception>
    /// <exception cref="InvalidOperationException">Git fails.</exception>
    /// <exception cref="TimeoutException">Git does not finish in time.</exception>
    public async Task<IReadOnlyList<GitChange>> Changes(string from, string to, CancellationToken cancellationToken)
    {
        RequireCommit(from);
        RequireCommit(to);
        var list = await _git.Read("Git could not compare the commits", null, ["diff-tree", "-r", "-z", "--raw", "--no-abbrev", "--no-renames", from, to], cancellationToken).ConfigureAwait(false);
        return [.. RawChange.Parse(list).Select(static change => new GitChange(change.Path, change.Kind))];
    }

    /// <summary>Returns the difference between two commits. Attributes in the commits cannot hide a file, but Git only names a file with null bytes.</summary>
    /// <param name="from">The older commit.</param>
    /// <param name="to">The newer commit.</param>
    /// <param name="maxBytes">The most bytes to return.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="ArgumentException">A commit is not a full commit name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is not positive.</exception>
    /// <exception cref="InvalidOperationException">Git fails.</exception>
    /// <exception cref="TimeoutException">Git does not finish in time.</exception>
    public async Task<GitDiff> Diff(string from, string to, int maxBytes, CancellationToken cancellationToken)
    {
        RequireCommit(from);
        RequireCommit(to);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        return await _git.ReadStart("Git could not compare the commits", ["diff", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames", from, to], maxBytes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a branch on a server. Nothing happens when the branch has the commit already, and a branch with another commit is never changed.</summary>
    /// <param name="remote">The repository on the server.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="branch">The new branch.</param>
    /// <param name="cancellationToken">The token that cancels the upload.</param>
    /// <exception cref="ArgumentNullException"><paramref name="remote"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="commit"/> is not a full commit name, or <paramref name="branch"/> is not the name of a branch.</exception>
    /// <exception cref="InvalidOperationException">The server refuses, or the branch has another commit.</exception>
    /// <exception cref="TimeoutException">The server does not answer in time. It can have created the branch.</exception>
    public async Task Push(GitRemote remote, string commit, string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(remote);
        RequireCommit(commit);
        var reference = await Reference(branch, cancellationToken).ConfigureAwait(false);

        // WHY: The empty expectation after the colon means that the branch must not exist.
        await _git.Ask(remote, "Git could not push the branch", ["push", "--quiet", $"--force-with-lease={reference}:", "--", remote.Address.AbsoluteUri, $"{commit}:{reference}"], cancellationToken).ConfigureAwait(false);
    }

    private static void RequireAbsolute(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        if (!Path.IsPathFullyQualified(directory))
        {
            throw new ArgumentException("The directory must be an absolute path.", nameof(directory));
        }
    }

    private static void RequireCommit(string commit)
    {
        ArgumentNullException.ThrowIfNull(commit);
        if (!CommitName().IsMatch(commit))
        {
            throw new ArgumentException("A commit must be a full commit name of 40 hexadecimal digits.", nameof(commit));
        }
    }

    [GeneratedRegex("^ref: refs/heads/([^\t\n]+)\tHEAD$", RegexOptions.Multiline)]
    private static partial Regex DefaultBranchLine();

    [GeneratedRegex("^[0-9a-f]{40}\\z")]
    private static partial Regex CommitName();

    private async Task<string> Reference(string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(branch);
        var reference = "refs/heads/" + branch;
        return await _git.Succeeds(["check-ref-format", reference], cancellationToken).ConfigureAwait(false)
            ? reference
            : throw new ArgumentException("This is not the name of a branch.", nameof(branch));
    }
}
