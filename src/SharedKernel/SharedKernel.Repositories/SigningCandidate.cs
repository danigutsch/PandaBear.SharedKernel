using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>
/// The signed commit of a publication that has not finished, kept in references of the checkout so that a later run
/// continues with the same commit, also when the remote took it and the answer was lost.
/// </summary>
/// <param name="CommitReference">The reference of the signed commit.</param>
/// <param name="LeaseReference">The reference of an earlier signed commit that the remote already has.</param>
/// <param name="Commit">The signed commit, or <see langword="null"/> when none is saved.</param>
/// <param name="PublishedTip">The earlier signed commit that the remote has, or <see langword="null"/>.</param>
internal sealed record SigningCandidate(string CommitReference, string LeaseReference, string? Commit, string? PublishedTip)
{
    /// <summary>Reads what an earlier run saved for the same branch, destination, commits and key.</summary>
    /// <param name="git">Reads the references.</param>
    /// <param name="context">The values that identify the publication; only their hash is saved.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public static async Task<SigningCandidate> Read(SigningGit git, string[] context, CancellationToken cancellationToken)
    {
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0', context))));
        var commitReference = "refs/signing/branch/" + id;
        var leaseReference = "refs/signing/lease/" + id;
        var commit = await git.FindReference(commitReference, cancellationToken).ConfigureAwait(false);
        var published = commit is null ? null : await git.FindReference(leaseReference, cancellationToken).ConfigureAwait(false);
        return new SigningCandidate(commitReference, leaseReference, commit, published);
    }

    /// <summary>
    /// Refuses a saved commit that has no trusted signature, or another tree, parent, author or message than the reviewed
    /// branch. Anyone who can write the references can save a commit there.
    /// </summary>
    /// <exception cref="InvalidOperationException">A saved commit does not match.</exception>
    public async Task Verify(SigningGit git, SigningProposal proposal, CancellationToken cancellationToken)
    {
        foreach (var commit in new[] { Commit, PublishedTip }.OfType<string>())
        {
            if (!await git.Trusts(commit, cancellationToken).ConfigureAwait(false)
                || !await proposal.IsContentOf(git, commit, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException($"The saved signed commit does not match the reviewed branch and its trust policy. Inspect {CommitReference}, and delete it to sign again.");
            }
        }
    }

    /// <summary>
    /// Saves a new signed commit instead of the present one. When the remote already has the present one, its id stays as
    /// the only other tip that a later push may replace.
    /// </summary>
    /// <exception cref="InvalidOperationException">Another run changed the references.</exception>
    public async Task<SigningCandidate> Replace(SigningGit git, string commit, string? remoteTip, CancellationToken cancellationToken)
    {
        var updates = Commit is null ? $"create {CommitReference} {commit}\n" : $"update {CommitReference} {commit} {Commit}\n";
        var published = PublishedTip;
        if (remoteTip is not null && Commit == remoteTip)
        {
            updates += published is null ? $"create {LeaseReference} {remoteTip}\n" : $"update {LeaseReference} {remoteTip} {published}\n";
            published = remoteTip;
        }

        await git.UpdateReferences(
            updates, "sign-branch", "Another signing run changed the saved commit. Review it and retry.", cancellationToken).ConfigureAwait(false);
        return this with { Commit = commit, PublishedTip = published };
    }

    /// <summary>Moves the local branch to the published commit and removes the saved references, all or nothing.</summary>
    /// <exception cref="InvalidOperationException">The branch or a reference has changed.</exception>
    public async Task Adopt(SigningGit git, string branch, string original, CancellationToken cancellationToken)
    {
        var updates = $"update {branch} {Commit} {original}\ndelete {CommitReference} {Commit}\n";
        if (PublishedTip is not null)
        {
            updates += $"delete {LeaseReference} {PublishedTip}\n";
        }

        await git.UpdateReferences(
            updates, "sign-branch", $"{Commit} is published, but the local branch changed before it could follow.", cancellationToken).ConfigureAwait(false);
    }
}
