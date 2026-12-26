using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>
/// Signs commits that someone else made, such as an agent, with the Git configuration, signing key and agent of the person
/// who runs it. A run previews unless it is told to apply, and then it needs the value of the preview that was reviewed. The
/// commits and the whole Git directory can come from someone who is not trusted: the configuration of the repository chooses
/// no key, trust, program or credentials, and its hooks do not run.
/// </summary>
public static class CommitSigner
{
    /// <summary>
    /// Adds a signed commit without changes on top of a <c>HEAD</c> that the selected key did not sign. The commit has the
    /// tree of <c>HEAD</c> and names its id, so staged and unstaged work stays as it is and the reviewed commit keeps its id.
    /// </summary>
    /// <param name="directory">A directory of the checkout, which must be on a branch.</param>
    /// <param name="apply">Whether to sign. Otherwise nothing changes.</param>
    /// <param name="review">The value on the last line of the preview that was reviewed, which <paramref name="apply"/> needs. When anything that the preview showed is different now, the run is refused.</param>
    /// <param name="output">Receives what is signed.</param>
    /// <param name="error">Receives why the run was refused.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>0 when <c>HEAD</c> has a trusted signature of the selected key, 1 when a preview found that it has none, and 2 when the run was refused; then the branch is unchanged.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> SignHead(string directory, bool apply, string? review, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await SignHead(directory, SigningHost.Default, apply, review, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Replaces the commits of a branch beyond its base with one signed commit, pushes it to the upstream branch with a
    /// lease on the tip that was reviewed, or creates it when the remote does not have it, and then moves the local branch. The commit keeps the tree, the author and author
    /// date of the first commit, and every message.
    /// </summary>
    /// <param name="directory">A directory of the checkout, which must be on the branch to sign.</param>
    /// <param name="baseRevision">What the branch starts from: a full commit id, or a remote-tracking branch such as <c>origin/main</c>, which its remote must confirm.</param>
    /// <param name="apply">Whether to sign and push. Otherwise nothing changes.</param>
    /// <param name="review">The value on the last line of the preview that was reviewed, which <paramref name="apply"/> needs. When anything that the preview showed is different now, the run is refused.</param>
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
        string directory, string baseRevision, bool apply, string? review, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await SignBranch(directory, baseRevision, SigningHost.Default, apply, review, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>Signs <c>HEAD</c> with the programs and environment of <paramref name="host"/>.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static async Task<int> SignHead(
        string directory, SigningHost host, bool apply, string? review, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await SigningRefusal.Report(error, async () =>
        {
            SigningReview.RequireComplete(apply, review);
            var git = await SigningGit.Open(host, directory, cancellationToken).ConfigureAwait(false);
            var branch = await git.ReadBranch(cancellationToken).ConfigureAwait(false);
            var head = await git.ReadCommit(branch, cancellationToken).ConfigureAwait(false);
            var key = await SelectedSigningKey.Read(git, cancellationToken).ConfigureAwait(false);
            if (await git.Trusts(head, cancellationToken).ConfigureAwait(false) && await key.Signed(head, cancellationToken).ConfigureAwait(false))
            {
                await SigningPreview.WriteSigned(output, branch, head, cancellationToken).ConfigureAwait(false);
                return ToolExitCodes.Success;
            }

            var proposal = await SigningProposal.Attest(git, head, cancellationToken).ConfigureAwait(false);
            SigningReview proposed = new("sign-head", $"Sign {head} of {branch} with an empty child commit.",
                [
                    ("branch", branch), ("commit", head), ("tree", proposal.Tree), ("parent", proposal.Parent),
                    ("committer", $"{proposal.Committer[0]} <{proposal.Committer[1]}>"), ("key", key.Fingerprint), ("key format", key.Format),
                ],
                proposal.Message);
            proposed.RequireReviewed(review);
            await proposed.Write(output, apply, cancellationToken).ConfigureAwait(false);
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
        string directory, string baseRevision, SigningHost host, bool apply, string? review, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(baseRevision);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await SigningRefusal.Report(error, async () =>
        {
            SigningReview.RequireComplete(apply, review);
            var git = await SigningGit.Open(host, directory, cancellationToken).ConfigureAwait(false);
            var branch = await git.ReadBranch(cancellationToken).ConfigureAwait(false);
            var tip = await git.ReadCommit(branch, cancellationToken).ConfigureAwait(false);
            var key = await SelectedSigningKey.Read(git, cancellationToken).ConfigureAwait(false);
            return await new SigningBranch(git, key, branch, tip).Run(baseRevision, apply, review, output, cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }
}
