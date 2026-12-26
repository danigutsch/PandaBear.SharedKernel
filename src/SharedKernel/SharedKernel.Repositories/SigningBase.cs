namespace SharedKernel.Repositories;

/// <summary>What a branch starts from.</summary>
/// <param name="Reference">The complete name of the remote-tracking branch, or an empty text for a commit id.</param>
/// <param name="Commit">The commit that the person named.</param>
/// <param name="Parent">The merge base with the branch, which becomes the parent of the signed commit.</param>
internal sealed record SigningBase(string Reference, string Commit, string Parent)
{
    private const string Tracking = "refs/remotes/";

    /// <summary>Reads the base of a branch.</summary>
    /// <param name="git">Reads the commits.</param>
    /// <param name="revision">The full commit id or remote-tracking branch.</param>
    /// <param name="tip">The tip of the branch.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The revision cannot be a base, or the branch has no commits beyond it.</exception>
    public static async Task<SigningBase> Read(SigningGit git, string revision, string tip, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(revision) || revision.StartsWith('-', StringComparison.Ordinal) || revision.Any(char.IsControl))
        {
            throw new InvalidOperationException("The base revision must be a name or a commit id that does not start with '-'.");
        }

        var isId = SigningGit.IsCommitId(revision);
        var reference = isId
            ? string.Empty
            : await git.Read(["rev-parse", "--verify", "--symbolic-full-name", "--end-of-options", revision], cancellationToken).ConfigureAwait(false);
        if (!isId && !reference.StartsWith(Tracking, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The base revision must be a full commit id or the name of a remote-tracking branch, such as origin/main, that no local branch or tag shares.");
        }

        var commit = await git.ReadCommit(isId ? revision : reference, cancellationToken).ConfigureAwait(false);
        var parent = await git.Read(["merge-base", commit, tip], cancellationToken).ConfigureAwait(false);
        return parent == tip
            ? throw new InvalidOperationException("The branch has no commits beyond its base.")
            : new SigningBase(reference, commit, parent);
    }

    /// <summary>
    /// Returns the complete name of the base on a remote, or <see langword="null"/> when the base is a commit id or belongs to
    /// another remote. The name decides, because the repository can configure which branch a tracking reference follows.
    /// </summary>
    public string? FindBranch(string remote)
    {
        var prefix = Tracking + remote + "/";
        return Reference.StartsWith(prefix, StringComparison.Ordinal) ? "refs/heads/" + Reference[prefix.Length..] : null;
    }

    /// <summary>Returns the text of the base for the review, which says when the remote did not confirm it.</summary>
    public string Describe(string remote) => FindBranch(remote) is null ? $"{Commit} (not checked against the remote)" : Reference;

    /// <summary>
    /// Refuses a parent that is not in the branch of the remote. The checkout can move a tracking reference, and the commits
    /// behind it would then be published without a review.
    /// </summary>
    /// <param name="git">Compares the commits.</param>
    /// <param name="remote">The name of the remote that receives the push.</param>
    /// <param name="remoteTip">The tip that the remote reports for the base, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The remote does not have the parent in that branch, or the checkout cannot tell.</exception>
    public async Task RequirePublished(SigningGit git, string remote, string? remoteTip, CancellationToken cancellationToken)
    {
        if (FindBranch(remote) is not { } branch || remoteTip == Parent)
        {
            return;
        }

        if (remoteTip is null)
        {
            throw new InvalidOperationException($"The remote has no branch {branch} that could confirm the base {Reference}.");
        }

        if (!await git.Succeeds(["cat-file", "-e", remoteTip + "^{commit}"], cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"The remote has a newer {branch} than the checkout. Fetch {remote}, and then run the preview again.");
        }

        if (!await git.Succeeds(["merge-base", "--is-ancestor", Parent, remoteTip], cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException(
                $"{Reference} has commits that the remote does not have in {branch}, and the push would publish them without a review. Fetch {remote}, and then run the preview again.");
        }
    }
}
