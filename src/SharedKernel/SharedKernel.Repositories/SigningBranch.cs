using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Replaces the commits of the checked-out branch with one signed commit.</summary>
/// <param name="git">Runs Git in the checkout.</param>
/// <param name="key">The key that signs.</param>
/// <param name="branch">The complete name of the branch.</param>
/// <param name="original">The tip of the branch.</param>
internal sealed class SigningBranch(SigningGit git, SelectedSigningKey key, string branch, string original)
{
    /// <summary>Previews or publishes the signed commit.</summary>
    /// <param name="baseRevision">The full commit id or remote-tracking branch that the branch starts from.</param>
    /// <param name="apply">Whether to sign and push.</param>
    /// <param name="review">The value of the preview that was reviewed, or <see langword="null"/> for a preview.</param>
    /// <param name="output">Receives the proposal.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>0 when the branch is one signed commit on the remote, or 1 after a preview of a change.</returns>
    /// <exception cref="InvalidOperationException">A guard refuses the branch, or a step failed.</exception>
    public async Task<int> Run(string baseRevision, bool apply, string? review, TextWriter output, CancellationToken cancellationToken)
    {
        var start = await SigningBase.Read(git, baseRevision, original, cancellationToken).ConfigureAwait(false);
        var upstream = await SigningUpstream.Read(git, branch, cancellationToken).ConfigureAwait(false);
        upstream.RequireReplaceable(branch, start.Reference);
        if (await git.HasStagedChanges(original, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Commit or unstage the staged changes before you sign the branch.");
        }

        var remote = await SigningRemote.Open(git, upstream.Remote, cancellationToken).ConfigureAwait(false);
        var (remoteTip, baseTip) = await remote.ReadTips(upstream.Target, start.FindBranch(upstream.Remote), cancellationToken).ConfigureAwait(false);
        await start.RequirePublished(git, upstream.Remote, baseTip, cancellationToken).ConfigureAwait(false);
        var history = await git.Read(["rev-list", "--reverse", start.Parent + ".." + original], cancellationToken).ConfigureAwait(false);
        var commits = history.ReplaceLineEndings("\n").Split('\n');
        if (commits.Length == 1 && remoteTip == original
            && await git.Trusts(original, cancellationToken).ConfigureAwait(false)
            && await key.Signed(original, cancellationToken).ConfigureAwait(false))
        {
            await SigningPreview.WriteSigned(output, branch, original, cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        var proposal = await SigningProposal.Read(git, start.Parent, commits[0], original, cancellationToken).ConfigureAwait(false);
        var candidate = await SigningCandidate.Read(
            git, [branch, upstream.Target, remote.Address, start.Parent, original, key.Value], cancellationToken).ConfigureAwait(false);
        await candidate.Verify(git, proposal, cancellationToken).ConfigureAwait(false);
        await RequireReviewedTip(candidate, upstream, remoteTip, cancellationToken).ConfigureAwait(false);
        var proposed = Describe(proposal, start, upstream, remote.Address, remoteTip, commits.Length);
        proposed.RequireReviewed(review);
        await proposed.Write(output, apply, cancellationToken).ConfigureAwait(false);
        if (!apply)
        {
            return ToolExitCodes.Failed;
        }

        candidate = await Renew(candidate, proposal, remoteTip, cancellationToken).ConfigureAwait(false);
        await Publish(candidate, upstream, remote, remoteTip, output, cancellationToken).ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    private SigningReview Describe(
        SigningProposal proposal, SigningBase start, SigningUpstream upstream, string address, string remoteTip, int commitCount) =>
        new(
            "sign-branch",
            $"Sign {commitCount.ToString(CultureInfo.InvariantCulture)} commit(s) of {branch} as one and push to {upstream.Remote} {upstream.Target}, which must still be {remoteTip}.",
            [
                ("branch", branch), ("base", start.Describe(upstream.Remote)),
                ("push remote", upstream.Remote), ("push target", upstream.Target), ("remote commit", remoteTip),
                ("author", $"{proposal.Author[0]} <{proposal.Author[1]}>"), ("author date", proposal.Author[2]),
                ("commit", original), ("tree", proposal.Tree), ("parent", proposal.Parent),
                ("push address", address), ("committer", $"{proposal.Committer[0]} <{proposal.Committer[1]}>"), ("key", key.Fingerprint), ("key format", key.Format),
            ],
            proposal.Message);

    private async Task RequireReviewedTip(SigningCandidate candidate, SigningUpstream upstream, string remoteTip, CancellationToken cancellationToken)
    {
        var isReviewed = remoteTip == candidate.Commit
            || (candidate.PublishedTip is { } published
                ? remoteTip == published
                : remoteTip == upstream.FetchedTip
                    && await git.Succeeds(["merge-base", "--is-ancestor", remoteTip, original], cancellationToken).ConfigureAwait(false));
        if (!isReviewed)
        {
            throw new InvalidOperationException("The remote branch has changed. Fetch and review its commits.");
        }
    }

    private async Task<SigningCandidate> Renew(
        SigningCandidate candidate, SigningProposal proposal, string remoteTip, CancellationToken cancellationToken)
    {
        if (candidate.Commit is { } saved
            && await key.Signed(saved, cancellationToken).ConfigureAwait(false)
            && await proposal.HasCommitterOf(git, saved, cancellationToken).ConfigureAwait(false))
        {
            return candidate;
        }

        var commit = await key.Sign(proposal, cancellationToken).ConfigureAwait(false);
        await git.RequireCheckout(branch, cancellationToken).ConfigureAwait(false);
        return await candidate.Replace(git, commit, remoteTip, cancellationToken).ConfigureAwait(false);
    }

    private async Task Publish(
        SigningCandidate candidate, SigningUpstream upstream, SigningRemote remote, string remoteTip, TextWriter output, CancellationToken cancellationToken)
    {
        var commit = candidate.Commit!;
        if (commit != remoteTip)
        {
            await git.RequireCheckout(branch, cancellationToken).ConfigureAwait(false);
            await remote.Push(upstream.Target, commit, remoteTip, cancellationToken).ConfigureAwait(false);
        }

        await git.RequireCheckout(branch, cancellationToken).ConfigureAwait(false);
        await candidate.Adopt(git, branch, original, cancellationToken).ConfigureAwait(false);
        var isFollowed = await git.Succeeds(
            ["update-ref", "-m", "sign-branch push", upstream.Tracking, commit, upstream.FetchedTip], cancellationToken).ConfigureAwait(false);
        var message = isFollowed ? $"Published {commit}." : $"Published {commit}. Fetch {upstream.Remote} to refresh its tracking reference.";
        await output.WriteLineAsync(SigningRefusal.Escape(message).AsMemory(), cancellationToken).ConfigureAwait(false);
    }
}
