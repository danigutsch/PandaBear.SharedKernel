using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Reads the local commits of a range as <see cref="PlannedCommit"/> values and refuses, before anything is sent, every
/// commit that <see cref="BranchPublisher"/> cannot reproduce: a merge, a root commit, a symlink, a submodule, or a
/// commit without file changes.
/// </summary>
/// <param name="directory">The working directory of the repository.</param>
public sealed class GitCommitReader(string directory)
{
    private const string Symlink = "120000";
    private const string Submodule = "160000";
    private const string Executable = "100755";
    private const string Regular = "100644";
    private const string Absent = "000000";

    /// <summary>Resolves a revision to the id of a commit.</summary>
    /// <param name="revision">A branch, tag, or id.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="revision"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException"><paramref name="revision"/> is not a commit.</exception>
    public async Task<string> Resolve(string revision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(revision);
        var output = await GitProcess.Run(directory, ["rev-parse", "--verify", "--end-of-options", revision + "^{commit}"], cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(output).Trim();
    }

    /// <summary>Reads the commits of <c>baseId..headId</c>, oldest first.</summary>
    /// <param name="baseId">The commit that the remote branch starts from.</param>
    /// <param name="headId">The newest commit to publish.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The commits, empty when the range holds none.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">A commit cannot be reproduced; the message names the commit and, where one applies, the path.</exception>
    public async Task<IReadOnlyList<PlannedCommit>> Read(string baseId, string headId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseId);
        ArgumentNullException.ThrowIfNull(headId);
        var list = await GitProcess.Run(directory, ["rev-list", "--reverse", "--parents", "--end-of-options", baseId + ".." + headId], cancellationToken).ConfigureAwait(false);
        var commits = new List<PlannedCommit>();
        foreach (var line in Encoding.UTF8.GetString(list).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            commits.Add(await ReadCommit(line.Split(' '), cancellationToken).ConfigureAwait(false));
        }

        return commits;
    }

    /// <summary>Reads the content of a blob.</summary>
    /// <param name="blobId">The Git object id of a file's content.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blobId"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">The object does not exist.</exception>
    public async Task<byte[]> ReadBlob(string blobId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blobId);
        return await GitProcess.Run(directory, ["cat-file", "blob", blobId], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns whether <paramref name="ancestorId"/> is <paramref name="descendantId"/> or one of its ancestors.</summary>
    /// <param name="ancestorId">The commit that may be reachable.</param>
    /// <param name="descendantId">The commit to reach it from.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">A commit does not exist.</exception>
    public async Task<bool> IsAncestor(string ancestorId, string descendantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ancestorId);
        ArgumentNullException.ThrowIfNull(descendantId);
        string[] arguments = ["merge-base", "--is-ancestor", "--end-of-options", ancestorId, descendantId];
        var output = await GitProcess.Capture(directory, arguments, ReadOnlyMemory<byte>.Empty, [], GitStartInfo.Timeout, cancellationToken).ConfigureAwait(false);
        return output.ExitCode switch
        {
            0 => true,
            1 => false,
            _ => throw GitProcess.Failure(arguments, output),
        };
    }

    /// <summary>
    /// Merges two commits without touching the working tree or a branch and returns the tree of the result. <c>git</c>
    /// exits with 1 for a conflict and for a commit that it cannot merge; only a conflict writes a tree.
    /// </summary>
    /// <param name="oursId">The commit that receives the merge.</param>
    /// <param name="theirsId">The commit to merge.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The id of the merged tree, or <see langword="null"/> when the merge has a conflict.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">A commit does not exist, or <c>git</c> has no <c>merge-tree --write-tree</c>.</exception>
    public async Task<string?> MergeTree(string oursId, string theirsId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(oursId);
        ArgumentNullException.ThrowIfNull(theirsId);
        string[] arguments = ["merge-tree", "--write-tree", "--no-messages", "--end-of-options", oursId, theirsId];
        var output = await GitProcess.Capture(directory, arguments, ReadOnlyMemory<byte>.Empty, [], GitStartInfo.Timeout, cancellationToken).ConfigureAwait(false);
        return output.ExitCode switch
        {
            0 => Encoding.UTF8.GetString(output.StandardOutput.Span).Trim(),
            1 when !output.StandardOutput.IsEmpty => null,
            _ => throw GitProcess.Failure(arguments, output),
        };
    }

    private static string? Problem(string oldMode, string newMode) =>
        Submodule == oldMode || Submodule == newMode ? "a submodule"
        : Symlink == oldMode || Symlink == newMode ? "a symlink"
        : newMode is not (Regular or Executable or Absent) ? "an unsupported file mode"
        : null;

    private async Task<PlannedCommit> ReadCommit(string[] fields, CancellationToken cancellationToken)
    {
        var id = fields[0];
        if (fields.Length != 2)
        {
            var kind = fields.Length == 1 ? "a root commit" : "a merge commit";
            throw new GitHubAppException($"Commit {id} is {kind}, which publish cannot reproduce.");
        }

        var raw = await GitProcess.Run(directory, ["diff-tree", "--raw", "-r", "-z", "--no-renames", "--no-commit-id", id], cancellationToken).ConfigureAwait(false);
        var changes = ParseChanges(id, Encoding.UTF8.GetString(raw));
        var message = await GitProcess.Run(directory, ["show", "--no-patch", "--format=%B", "--end-of-options", id], cancellationToken).ConfigureAwait(false);
        var tree = await GitProcess.Run(directory, ["rev-parse", "--verify", "--end-of-options", id + "^{tree}"], cancellationToken).ConfigureAwait(false);
        var (headline, body) = SplitMessage(Encoding.UTF8.GetString(message));
        return changes.Count == 0 || headline.Length == 0
            ? throw new GitHubAppException($"Commit {id} has {(changes.Count == 0 ? "no file changes" : "an empty message")}, which publish cannot reproduce.")
            : new PlannedCommit(id, headline, body, changes) { TreeId = Encoding.UTF8.GetString(tree).Trim() };
    }

    private static List<FileChange> ParseChanges(string id, string raw)
    {
        var tokens = raw.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var changes = new List<FileChange>();
        for (var index = 0; index + 1 < tokens.Length; index += 2)
        {
            var meta = tokens[index].TrimStart(':').Split(' ');
            var path = tokens[index + 1];
            var status = meta[4][0];
            if (Problem(meta[0], meta[1]) is { } problem)
            {
                throw new GitHubAppException($"Commit {id} changes '{path}' as {problem}, which publish cannot reproduce.");
            }

            changes.Add(new FileChange(path, status == 'D' ? null : meta[3]) { IsExecutable = meta[1] == Executable, WasExecutable = meta[0] == Executable });
        }

        return changes;
    }

    private static (string Headline, string? Body) SplitMessage(string message)
    {
        var text = message.Trim();
        var newline = text.IndexOf('\n', StringComparison.Ordinal);
        if (newline < 0)
        {
            return (text, null);
        }

        var body = text[newline..].Trim();
        return (text[..newline].TrimEnd(), body.Length == 0 ? null : body);
    }
}
