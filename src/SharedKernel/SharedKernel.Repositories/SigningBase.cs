namespace SharedKernel.Repositories;

/// <summary>What a branch starts from.</summary>
/// <param name="Reference">The complete name of the remote-tracking branch, or an empty text for a commit id.</param>
/// <param name="Remote">The name of the remote that the reference follows, or an empty text for a commit id.</param>
/// <param name="Commit">The commit that the person named.</param>
/// <param name="Parent">The merge base with the branch, which becomes the parent of the signed commit.</param>
internal sealed record SigningBase(string Reference, string Remote, string Commit, string Parent)
{
    private const string Tracking = "refs/remotes/";

    /// <summary>
    /// Gets the complete name of the base on its remote, or <see langword="null"/> for a commit id. The name decides,
    /// because the repository can configure which branch a tracking reference follows.
    /// </summary>
    public string? Branch => Reference.Length == 0 ? null : "refs/heads/" + Reference[(Tracking.Length + Remote.Length + 1)..];

    /// <summary>Gets the text of the base for the review.</summary>
    public string Description => Reference.Length == 0 ? Commit : Reference;

    /// <summary>Gets what the person must know about commits that the push may publish and the preview does not show, or <see langword="null"/>.</summary>
    public string? Warning { get; private init; } = Reference.Length == 0
        ? $"The base {Commit} is not checked against the remote. The push publishes every commit before it that the remote does not have, and this preview does not show them."
        : null;

    /// <summary>Reads the base of a branch.</summary>
    /// <param name="git">Reads the commits.</param>
    /// <param name="revision">The full commit id or remote-tracking branch.</param>
    /// <param name="tip">The tip of the branch.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The revision cannot be a base, its name is too long to review, or the branch has no commits beyond it.</exception>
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

        SigningPreview.RequireReviewable("base", reference);
        var remote = isId ? string.Empty : await FindRemote(git, reference, cancellationToken).ConfigureAwait(false);
        var commit = await git.ReadCommit(isId ? revision : reference, cancellationToken).ConfigureAwait(false);
        var parent = await git.Read(["merge-base", commit, tip], cancellationToken).ConfigureAwait(false);
        return parent == tip
            ? throw new InvalidOperationException("The branch has no commits beyond its base.")
            : new SigningBase(reference, remote, commit, parent);
    }

    /// <summary>
    /// Refuses a parent that is not in the branch of the remote. The checkout can move a tracking reference, and the commits
    /// behind it would then be published without a review.
    /// </summary>
    /// <param name="git">Compares the commits.</param>
    /// <param name="remote">The remote that was asked for the base.</param>
    /// <param name="remoteTip">The tip that it reports for the base, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The remote does not have the parent in that branch, or the checkout cannot tell.</exception>
    public async Task RequirePublished(SigningGit git, SigningRemote remote, string? remoteTip, CancellationToken cancellationToken)
    {
        if (Branch is null || await IsIn(git, remoteTip, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var isKnown = remoteTip is not null && await git.Succeeds(["cat-file", "-e", remoteTip + "^{commit}"], cancellationToken).ConfigureAwait(false);
        var isElsewhere = await remote.IsNotFetched(cancellationToken).ConfigureAwait(false);
        var name = isElsewhere ? "push address" : "remote";
        var reason = remoteTip is null
            ? $"The {name} has no branch {Branch} that could confirm the base {Reference}."
            : isKnown
                ? $"{Reference} has commits that the {name} does not have in {Branch}, and the push would publish them without a review."
                : $"The {name} has a newer {Branch} than the checkout.";
        throw new InvalidOperationException(reason + (isElsewhere
            ? $" The push address is not the address that {Remote} fetches from, such as a fork. Bring {Branch} at the push address in line with it, or add the original repository as a remote of its own and name its branch as the base."
            : $" Fetch {Remote}, and then run the preview again."));
    }

    /// <summary>
    /// Returns this base, with a warning when no tip of the push remote contains the parent. A base that another remote
    /// confirms is acceptable then, because a fork can be behind.
    /// </summary>
    /// <param name="git">Compares the commits.</param>
    /// <param name="pushTips">The tips that the push remote reports, or <see langword="null"/> for a branch that it does not have.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public async Task<SigningBase> WarnUnlessPushed(SigningGit git, string?[] pushTips, CancellationToken cancellationToken)
    {
        foreach (var tip in pushTips)
        {
            if (await IsIn(git, tip, cancellationToken).ConfigureAwait(false))
            {
                return this;
            }
        }

        return this with
        {
            Warning = $"The push remote does not confirm that it has {Parent}. The push may publish commits before the base that the push remote does not have, and this preview does not show them.",
        };
    }

    private async Task<bool> IsIn(SigningGit git, string? tip, CancellationToken cancellationToken) =>
        tip is not null && (tip == Parent || await git.Succeeds(["merge-base", "--is-ancestor", Parent, tip], cancellationToken).ConfigureAwait(false));

    private static async Task<string> FindRemote(SigningGit git, string reference, CancellationToken cancellationToken)
    {
        var names = await git.Read(["remote"], cancellationToken).ConfigureAwait(false);
        var matches = names.Split('\n').Select(static name => name.TrimEnd('\r'))
            .Where(name => name.Length > 0 && reference.StartsWith(Tracking + name + "/", StringComparison.Ordinal)).ToArray();
        return matches is [var remote]
            ? remote
            : throw new InvalidOperationException($"The base must be a branch that belongs to exactly one configured remote, and {reference} does not. Name a full commit id instead.");
    }
}
