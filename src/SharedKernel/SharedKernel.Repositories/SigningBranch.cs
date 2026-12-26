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
    private const string PushAddressLabel = "push address";
    private const string BaseAddressLabel = "base address";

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

        var remote = await SigningRemote.OpenForPush(git, upstream.Remote, cancellationToken).ConfigureAwait(false);
        var baseRemote = start.Branch is null || start.Remote == upstream.Remote
            ? null
            : await SigningRemote.OpenForFetch(git, start.Remote, cancellationToken).ConfigureAwait(false);
        await WriteAddresses(output, remote, baseRemote, cancellationToken).ConfigureAwait(false);
        (var remoteTip, start) = await ReadTips(start, upstream, remote, baseRemote, cancellationToken).ConfigureAwait(false);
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
        var proposed = Describe(proposal, start, upstream, remote.Address, baseRemote?.Address, remoteTip, commits.Length);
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

    /// <summary>Names the hosts before the first connection, which can offer a key or ask for a password.</summary>
    private static async Task WriteAddresses(TextWriter output, SigningRemote remote, SigningRemote? baseRemote, CancellationToken cancellationToken)
    {
        await output.WriteLineAsync(SigningPreview.Describe(PushAddressLabel, remote.Address).AsMemory(), cancellationToken).ConfigureAwait(false);
        if (baseRemote is not null)
        {
            await output.WriteLineAsync(SigningPreview.Describe(BaseAddressLabel, baseRemote.Address).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Checks the base on its remote. Returns the tip that the push may replace, or <see langword="null"/> when it creates the
    /// branch, and the base, with a warning when the push remote does not have it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The base is not published, or the fetched branch is gone.</exception>
    private async Task<(string? RemoteTip, SigningBase Start)> ReadTips(
        SigningBase start, SigningUpstream upstream, SigningRemote remote, SigningRemote? baseRemote, CancellationToken cancellationToken)
    {
        var (remoteTip, baseTip, defaultTip) = await remote.ReadTips(upstream.Target, start.Branch, cancellationToken).ConfigureAwait(false);
        if (remoteTip is null && upstream.FetchedTip is not null)
        {
            throw new InvalidOperationException(
                "The selected remote branch no longer exists. To create it again, remove its tracking reference first, for example with git fetch --prune.");
        }

        if (baseRemote is null)
        {
            await start.RequirePublished(git, remote, baseTip, cancellationToken).ConfigureAwait(false);
            return (remoteTip, start);
        }

        var confirmedTip = await baseRemote.ReadTip(start.Branch!, cancellationToken).ConfigureAwait(false);
        await start.RequirePublished(git, baseRemote, confirmedTip, cancellationToken).ConfigureAwait(false);
        return (remoteTip, await start.WarnUnlessPushed(git, [baseTip, defaultTip, remoteTip], cancellationToken).ConfigureAwait(false));
    }

    private SigningReview Describe(
        SigningProposal proposal, SigningBase start, SigningUpstream upstream, string address, string? baseAddress, string? remoteTip, int commitCount) =>
        new(
            "sign-branch",
            $"Sign {commitCount.ToString(CultureInfo.InvariantCulture)} commit(s) of {branch} as one and push to {upstream.Remote} {upstream.Target}, which must {(remoteTip is null ? "not exist yet" : "still be " + remoteTip)}.",
            [
                ("branch", branch), ("base", start.Description), .. baseAddress is null ? Array.Empty<(string, string)>() : [(BaseAddressLabel, baseAddress)],
                ("push remote", upstream.Remote), ("push target", upstream.Target), ("tracking reference", upstream.Tracking),
                ("remote commit", remoteTip ?? "none (the branch is created)"),
                ("author", $"{proposal.Author[0]} <{proposal.Author[1]}>"), ("author date", proposal.Author[2]),
                ("commit", original), ("tree", proposal.Tree), ("parent", proposal.Parent),
                (PushAddressLabel, address), ("committer", $"{proposal.Committer[0]} <{proposal.Committer[1]}>"), ("key", key.Fingerprint), ("key format", key.Format),
            ],
            proposal.Message,
            start.Warning);

    private async Task RequireReviewedTip(SigningCandidate candidate, SigningUpstream upstream, string? remoteTip, CancellationToken cancellationToken)
    {
        var isReviewed = remoteTip is null
            ? upstream.FetchedTip is null && candidate.PublishedTip is null
            : remoteTip == candidate.Commit || (candidate.PublishedTip is { } published
                ? remoteTip == published
                : remoteTip == upstream.FetchedTip
                    && await git.Succeeds(["merge-base", "--is-ancestor", remoteTip, original], cancellationToken).ConfigureAwait(false));
        if (!isReviewed)
        {
            throw new InvalidOperationException("The remote branch has changed. Fetch and review its commits.");
        }
    }

    private async Task<SigningCandidate> Renew(
        SigningCandidate candidate, SigningProposal proposal, string? remoteTip, CancellationToken cancellationToken)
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
        SigningCandidate candidate, SigningUpstream upstream, SigningRemote remote, string? remoteTip, TextWriter output, CancellationToken cancellationToken)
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
            ["update-ref", "-m", "sign-branch push", upstream.Tracking, commit, upstream.FetchedTip ?? string.Empty], cancellationToken).ConfigureAwait(false);
        var message = isFollowed ? $"Published {commit}." : $"Published {commit}. Fetch {upstream.Remote} to refresh its tracking reference.";
        await output.WriteLineAsync(SigningRefusal.Escape(message).AsMemory(), cancellationToken).ConfigureAwait(false);
    }
}
