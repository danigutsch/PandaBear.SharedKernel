using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>The Git work of a stack in one clone: the cascading rebase of its layers and the pushes.</summary>
/// <param name="git">Runs <c>git</c>.</param>
/// <param name="policy">The rules of the repository.</param>
/// <param name="verifySignatures">Whether commits that are not signed are refused. Only a test with a clone that holds no key turns it off.</param>
internal sealed class StackGit(GitClone git, TrainPolicy policy, bool verifySignatures = true)
{
    /// <summary>
    /// Rebases every layer, bottom first: the lowest onto the trunk, each other onto the new tip of the layer below it, from
    /// the old tip of that layer. Nothing is pushed unless every layer rebased and is signed; then all branches move in one
    /// atomic push, each only if the forge still has the head that was read. A conflict puts every branch back.
    /// </summary>
    /// <param name="layers">The stack, bottom first, each at the head that the forge has.</param>
    /// <param name="oldBase">The commit that the lowest layer was built on when the trunk no longer contains it, such as the tip of a parent that landed as a squash; otherwise <see langword="null"/>.</param>
    /// <param name="say">Reports what happens.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>Whether the stack is rebased on the forge.</returns>
    /// <exception cref="GitCommandException"><c>git</c> fails outside a rebase conflict.</exception>
    public async Task<bool> Restack(IReadOnlyList<QueuedPullRequest> layers, string? oldBase, Action<string> say, CancellationToken cancellationToken)
    {
        await git.Run(git.Root, GitClone.Network, cancellationToken, "fetch", "--quiet", policy.Remote, policy.Trunk).ConfigureAwait(false);
        List<string> temporary = [];
        List<(string Directory, string OldTip)> rebased = [];
        try
        {
            var onto = $"{policy.Remote}/{policy.Trunk}";
            var upstream = oldBase;
            foreach (var layer in layers)
            {
                var directory = await Checkout(layer, temporary, say, cancellationToken).ConfigureAwait(false);
                if (directory is null)
                {
                    await Restore(rebased, cancellationToken).ConfigureAwait(false);
                    return false;
                }

                rebased.Add((directory, layer.Sha));
                string[] rebase = upstream is null ? ["rebase", onto] : ["rebase", "--onto", onto, upstream];
                var result = await git.Try(directory, GitClone.Local, cancellationToken, rebase).ConfigureAwait(false);
                if (result.ExitCode != 0)
                {
                    await git.Try(directory, GitClone.Local, cancellationToken, "rebase", "--abort").ConfigureAwait(false);
                    await Restore(rebased, cancellationToken).ConfigureAwait(false);
                    say(Line(layer, $"the rebase onto {onto} conflicts; every branch is back where it was. Resolve it in {directory} and run the command again"));
                    return false;
                }

                if (verifySignatures && await git.UnsignedCommits(directory, $"{onto}..HEAD", cancellationToken).ConfigureAwait(false) is { Count: > 0 } unsigned)
                {
                    await Restore(rebased, cancellationToken).ConfigureAwait(false);
                    say(Line(layer, $"the rebased commits are not signed ({string.Join(", ", unsigned)}); check commit.gpgsign and user.signingkey. Every branch is back where it was"));
                    return false;
                }

                // WHY: the next layer moves from the old tip of this one onto its new tip, so only its own commits are replayed.
                upstream = layer.Sha;
                onto = await git.Run(directory, GitClone.Local, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false);
                say(Line(layer, onto == layer.Sha ? "already up to date" : $"rebased, {Short(layer.Sha)} -> {Short(onto)}"));
            }

            // WHY: one atomic push, so the forge never holds half a stack, and an explicit lease per branch, which a background fetch cannot defeat.
            await git.Run(
                git.Root,
                GitClone.Network,
                cancellationToken,
                ["push", "--quiet", "--atomic", .. layers.Select(static layer => $"--force-with-lease=refs/heads/{layer.Head}:{layer.Sha}"), policy.Remote, .. layers.Select(static layer => $"refs/heads/{layer.Head}:refs/heads/{layer.Head}")]).ConfigureAwait(false);
            say(string.Create(CultureInfo.InvariantCulture, $"pushed {layers.Count} branch(es) in one atomic push"));
            return true;
        }
        finally
        {
            foreach (var directory in temporary)
            {
                await git.Try(git.Root, GitClone.Local, CancellationToken.None, "worktree", "remove", "--force", directory).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Pushes the branches of a new stack in one atomic push, without force.</summary>
    /// <exception cref="GitCommandException">A branch does not exist, or the remote refuses the push, such as for a branch that has diverged.</exception>
    public async Task Push(IReadOnlyList<string> branches, CancellationToken cancellationToken) =>
        await git.Run(git.Root, GitClone.Network, cancellationToken, ["push", "--quiet", "--atomic", policy.Remote, .. branches.Select(static branch => $"refs/heads/{branch}:refs/heads/{branch}")]).ConfigureAwait(false);

    /// <summary>Returns the subject and the body of the newest commit of a branch, for the pull request that is opened for it.</summary>
    /// <exception cref="GitCommandException">The branch does not exist.</exception>
    public async Task<(string Subject, string Body)> Describe(string branch, CancellationToken cancellationToken)
    {
        var subject = await git.Run(git.Root, GitClone.Local, cancellationToken, "log", "-1", "--format=%s", $"refs/heads/{branch}").ConfigureAwait(false);
        var body = await git.Run(git.Root, GitClone.Local, cancellationToken, "log", "-1", "--format=%b", $"refs/heads/{branch}").ConfigureAwait(false);
        return (subject, body);
    }

    private static string Line(QueuedPullRequest layer, string text) => string.Create(CultureInfo.InvariantCulture, $"#{layer.Number} {layer.Head}: {text}");

    private static string Short(string sha) => sha[..Math.Min(12, sha.Length)];

    // Returns a clean worktree with the branch at the head that the forge has, or null after saying why there is none.
    private async Task<string?> Checkout(QueuedPullRequest layer, List<string> temporary, Action<string> say, CancellationToken cancellationToken)
    {
        var local = await git.Try(git.Root, GitClone.Local, cancellationToken, "rev-parse", "--verify", "--quiet", $"refs/heads/{layer.Head}").ConfigureAwait(false);
        if (local.ExitCode != 0 || local.Output != layer.Sha)
        {
            say(Line(layer, local.ExitCode != 0
                ? "this clone has no local branch of that name"
                : $"the local branch is at {Short(local.Output)} and the forge at {Short(layer.Sha)}; push or fetch first, so the rebase starts from what the forge has"));
            return null;
        }

        var worktrees = await git.Worktrees(cancellationToken).ConfigureAwait(false);
        var directory = worktrees.FirstOrDefault(entry => entry.Branch == layer.Head).Path;
        if (directory is null)
        {
            directory = Directory.CreateTempSubdirectory("forge-stack-").FullName;
            temporary.Add(directory);
            await git.Run(git.Root, GitClone.Local, cancellationToken, "worktree", "add", "--quiet", "--force", directory, layer.Head).ConfigureAwait(false);
            return directory;
        }

        var changes = await git.Run(directory, GitClone.Local, cancellationToken, "status", "--porcelain").ConfigureAwait(false);
        if (changes.Length > 0)
        {
            say(Line(layer, $"the worktree {directory} has uncommitted changes; commit them first"));
            return null;
        }

        return directory;
    }

    private async Task Restore(List<(string Directory, string OldTip)> rebased, CancellationToken cancellationToken)
    {
        // WHY: each of these worktrees was clean and at the old tip before this run, so the reset only undoes this run.
        foreach (var (directory, oldTip) in rebased)
        {
            await git.Try(directory, GitClone.Local, cancellationToken, "reset", "--quiet", "--hard", oldTip).ConfigureAwait(false);
        }
    }
}
