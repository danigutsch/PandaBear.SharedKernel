using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>
/// Signs commits that someone else made, such as an agent, with the Git configuration, signing key and agent of the person
/// who runs it. A run previews unless it is told to apply, and then it needs the id of the commit that was reviewed. The
/// commits and the whole Git directory can come from someone who is not trusted: the configuration of the repository chooses
/// no key, trust, program or credentials, and its hooks do not run.
/// </summary>
public static class CommitSigner
{
    /// <summary>
    /// Adds a signed commit without changes on top of an unsigned <c>HEAD</c>. The commit has the tree of <c>HEAD</c> and
    /// names its id, so staged and unstaged work stays as it is and the unsigned commit keeps its id.
    /// </summary>
    /// <param name="directory">A directory of the checkout, which must be on a branch.</param>
    /// <param name="apply">Whether to sign. Otherwise nothing changes.</param>
    /// <param name="expectedHead">The full id of the commit that was reviewed, which <paramref name="apply"/> needs. Another commit is refused.</param>
    /// <param name="output">Receives what is signed.</param>
    /// <param name="error">Receives why the run was refused.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>0 when <c>HEAD</c> has a signature of a trusted key, 1 when a preview found that it has none, and 2 when the run was refused; then the branch is unchanged.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> SignHead(string directory, bool apply, string? expectedHead, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await SignHead(directory, SigningHost.Default, apply, expectedHead, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Replaces the commits of a branch beyond its base with one signed commit, pushes it to the upstream branch with a
    /// lease on the tip that was reviewed, and then moves the local branch. The commit keeps the tree, the author and author
    /// date of the first commit, and every message.
    /// </summary>
    /// <param name="directory">A directory of the checkout, which must be on the branch to sign.</param>
    /// <param name="baseRevision">What the branch starts from: a full commit id, or a remote-tracking branch such as <c>origin/main</c>.</param>
    /// <param name="apply">Whether to sign and push. Otherwise nothing changes.</param>
    /// <param name="expectedHead">The full id of the tip that was reviewed, which <paramref name="apply"/> needs. Another commit is refused.</param>
    /// <param name="output">Receives what is signed and where it goes.</param>
    /// <param name="error">Receives why the run was refused.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>
    /// 0 when the branch is one signed commit on the remote, 1 when a preview found that it is not, and 2 when the run was
    /// refused or stopped. A signed commit that could not be pushed or adopted is kept under <c>refs/signing/</c> and used by the next run.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> SignBranch(
        string directory, string baseRevision, bool apply, string? expectedHead, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await SignBranch(directory, baseRevision, SigningHost.Default, apply, expectedHead, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>Signs <c>HEAD</c> with the programs and environment of <paramref name="host"/>.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static async Task<int> SignHead(
        string directory, SigningHost host, bool apply, string? expectedHead, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await SigningRefusal.Report(error, async () =>
        {
            var git = await SigningGit.Open(host, directory, cancellationToken).ConfigureAwait(false);
            var branch = await git.ReadBranch(cancellationToken).ConfigureAwait(false);
            var head = await git.ReadCommit(branch, cancellationToken).ConfigureAwait(false);
            RequireReviewed(branch, head, apply, expectedHead);
            if (await git.Trusts(head, cancellationToken).ConfigureAwait(false))
            {
                return ToolExitCodes.Success;
            }

            var key = await SelectedSigningKey.Read(host, git, cancellationToken).ConfigureAwait(false);
            var proposal = await SigningProposal.Attest(git, head, cancellationToken).ConfigureAwait(false);
            await SigningPreview.Write(output, $"{(apply ? string.Empty : "preview: ")}Sign {head} of {branch} with an empty child commit.",
                [
                    ("commit", head), ("tree", proposal.Tree), ("parent", proposal.Parent),
                    ("committer", $"{proposal.Committer[0]} <{proposal.Committer[1]}>"), ("key", key.Fingerprint),
                ],
                proposal.Message, cancellationToken).ConfigureAwait(false);
            if (!apply)
            {
                return ToolExitCodes.Failed;
            }

            var signed = await key.Sign(proposal, cancellationToken).ConfigureAwait(false);
            await git.RequireCheckout(branch, cancellationToken).ConfigureAwait(false);
            await git.Read(["update-ref", "-m", "sign-head", branch, signed, head], cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Signs a branch with the programs and environment of <paramref name="host"/>.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static async Task<int> SignBranch(
        string directory, string baseRevision, SigningHost host, bool apply, string? expectedHead, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(baseRevision);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await SigningRefusal.Report(error, async () =>
        {
            var git = await SigningGit.Open(host, directory, cancellationToken).ConfigureAwait(false);
            var branch = await git.ReadBranch(cancellationToken).ConfigureAwait(false);
            var head = await git.ReadCommit(branch, cancellationToken).ConfigureAwait(false);
            RequireReviewed(branch, head, apply, expectedHead);
            var key = await SelectedSigningKey.Read(host, git, cancellationToken).ConfigureAwait(false);
            return await new SigningBranch(git, key, branch, head).Run(baseRevision, apply, output, cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    private static void RequireReviewed(string branch, string head, bool apply, string? expectedHead)
    {
        if (expectedHead is null ? apply : !expectedHead.Equals(head, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The tip of {branch} is {head}, which is not the reviewed commit. Review a preview of it, and then name its full id.");
        }
    }
}
