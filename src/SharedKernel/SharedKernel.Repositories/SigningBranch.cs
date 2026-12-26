using System.Globalization;
using SharedKernel.InputNormalization;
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
    /// <param name="output">Receives the proposal.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>0 when the branch is one signed commit on the remote, or 1 after a preview of a change.</returns>
    /// <exception cref="InvalidOperationException">A guard refuses the branch, or a step failed.</exception>
    public async Task<int> Run(string baseRevision, bool apply, TextWriter output, CancellationToken cancellationToken)
    {
        var (parent, baseReference) = await ReadParent(baseRevision, cancellationToken).ConfigureAwait(false);
        var upstream = await SigningUpstream.Read(git, branch, cancellationToken).ConfigureAwait(false);
        upstream.RequireReplaceable(branch, baseReference);
        if (await git.HasChanges(original, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException(
                "Commit or set aside tracked changes before you sign the branch. When there are none, run git status once: it refreshes the index.");
        }

        var remote = await SigningRemote.Open(git, upstream.Remote, cancellationToken).ConfigureAwait(false);
        var remoteTip = await remote.ReadTip(upstream.Target, cancellationToken).ConfigureAwait(false);
        var history = await git.Read(["rev-list", "--reverse", parent + ".." + original], cancellationToken).ConfigureAwait(false);
        var commits = history.ReplaceLineEndings("\n").Split('\n');
        if (commits.Length == 1 && remoteTip == original
            && await git.Trusts(original, cancellationToken).ConfigureAwait(false)
            && await key.Signed(original, cancellationToken).ConfigureAwait(false))
        {
            return ToolExitCodes.Success;
        }

        var proposal = await SigningProposal.Read(git, parent, commits[0], original, cancellationToken).ConfigureAwait(false);
        var candidate = await SigningCandidate.Read(
            git, [branch, upstream.Target, remote.Address, parent, original, key.Value], cancellationToken).ConfigureAwait(false);
        await candidate.Verify(git, proposal, cancellationToken).ConfigureAwait(false);
        await RequireReviewedTip(candidate, upstream, remoteTip, cancellationToken).ConfigureAwait(false);
        var summary = $"{(apply ? string.Empty : "preview: ")}Sign {commits.Length.ToString(CultureInfo.InvariantCulture)} commit(s) of {branch} as one and push to {upstream.Remote} {upstream.Target}, which must still be {remoteTip}.";
        await SigningPreview.Write(output, summary,
            [
                ("author", $"{proposal.Author[0]} <{proposal.Author[1]}>"), ("commit", original), ("tree", proposal.Tree), ("parent", parent),
                ("push address", remote.Address), ("committer", $"{proposal.Committer[0]} <{proposal.Committer[1]}>"), ("key", key.Fingerprint),
            ],
            proposal.Message, cancellationToken).ConfigureAwait(false);
        if (!apply)
        {
            return ToolExitCodes.Failed;
        }

        candidate = await Renew(candidate, proposal, remoteTip, cancellationToken).ConfigureAwait(false);
        await Publish(candidate, upstream, remote, remoteTip, output, cancellationToken).ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    private async Task<(string Parent, string BaseReference)> ReadParent(string baseRevision, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(baseRevision) || baseRevision.StartsWith('-', StringComparison.Ordinal) || baseRevision.Any(char.IsControl))
        {
            throw new InvalidOperationException("The base revision must be a name or a commit id that does not start with '-'.");
        }

        var reference = SigningGit.IsCommitId(baseRevision)
            ? string.Empty
            : await git.Read(["rev-parse", "--verify", "--symbolic-full-name", "--end-of-options", baseRevision], cancellationToken).ConfigureAwait(false);
        if (reference.Length == 0 ? !SigningGit.IsCommitId(baseRevision) : !reference.StartsWith("refs/remotes/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The base revision must be a full commit id or the name of a remote-tracking branch, such as origin/main, that no local branch or tag shares.");
        }

        var baseCommit = await git.ReadCommit(reference.Length == 0 ? baseRevision : reference, cancellationToken).ConfigureAwait(false);
        var parent = await git.Read(["merge-base", baseCommit, original], cancellationToken).ConfigureAwait(false);
        return parent == original ? throw new InvalidOperationException("The branch has no commits beyond its base.") : (parent, reference);
    }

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
        await output.WriteLineAsync(ControlCharacters.Escape(message).AsMemory(), cancellationToken).ConfigureAwait(false);
    }
}
