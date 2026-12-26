using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Forge;

/// <summary>
/// A stack of pull requests: a chain in which the lowest targets the trunk and each other targets the branch of the one
/// below it. The chain is read from the open pull requests of the forge; nothing about it is stored.
/// </summary>
public sealed class StackedPullRequests
{
    private readonly IPullRequestForge _forge;
    private readonly ITrainGit _git;
    private readonly StackGit? _stackGit;
    private readonly TrainPolicy _policy;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly GitClone? _clone;
    private readonly TrainJournal? _journal;

    /// <summary>Creates the stack commands of the clone at <paramref name="root"/>.</summary>
    /// <param name="forge">The forge that hosts the repository.</param>
    /// <param name="root">A directory of the clone.</param>
    /// <param name="policy">The rules of the repository.</param>
    /// <exception cref="ArgumentNullException"><paramref name="forge"/> or <paramref name="policy"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank.</exception>
    public StackedPullRequests(IPullRequestForge forge, string root, TrainPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(forge);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(policy);
        _forge = forge;
        _policy = policy;
        _clone = new GitClone(root, PathExecutableResolver.Default);
        _git = new TrainGit(_clone, policy);
        _stackGit = new StackGit(_clone, policy);
        _time = TimeProvider.System;
        _delay = static async (time, cancellationToken) => await Task.Delay(time, TimeProvider.System, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates the stack commands with their Git work, clock, pauses and journal replaced.</summary>
    internal StackedPullRequests(IPullRequestForge forge, ITrainGit git, StackGit? stackGit, TrainPolicy policy, TimeProvider time, Func<TimeSpan, CancellationToken, Task> delay, TrainJournal? journal)
    {
        _forge = forge;
        _git = git;
        _stackGit = stackGit;
        _policy = policy;
        _time = time;
        _delay = delay;
        _journal = journal;
    }

    /// <summary>Describes the stack that ends at <paramref name="top"/>, bottom first, without changing anything.</summary>
    /// <param name="top">The number of the highest pull request of the stack.</param>
    /// <param name="cancellationToken">The token that cancels the reading.</param>
    /// <returns>One line per layer, or one line that says why there is no such stack.</returns>
    /// <exception cref="ForgeException">The forge refuses a request or does not answer.</exception>
    public async Task<IReadOnlyList<string>> View(long top, CancellationToken cancellationToken)
    {
        var (layers, problem) = await Read(top, cancellationToken).ConfigureAwait(false);
        return problem is not null
            ? [problem]
            : [.. layers.Select(static (layer, index) => string.Create(CultureInfo.InvariantCulture, $"{index + 1}. #{layer.Number} {layer.Head} -> {layer.Base}: {layer.Status.ToString().ToLowerInvariant()}, {layer.Behind} behind, {(layer.Mergeable ? "mergeable" : "not mergeable")} {layer.Title}"))];
    }

    /// <summary>
    /// Lands the whole stack with one round of checks: the trunk plus one merge commit per layer becomes a candidate pull
    /// request, and when its checks succeed it lands and every layer is closed. No layer is rebased. Nothing changes unless
    /// <paramref name="force"/> is set.
    /// </summary>
    /// <param name="top">The number of the highest pull request of the stack.</param>
    /// <param name="options">How long to wait for the checks and how often to ask.</param>
    /// <param name="force">Whether to act; without it the plan is only described.</param>
    /// <param name="say">Receives one line for everything that happens.</param>
    /// <param name="cancellationToken">The token that stops the waiting; the candidate is then removed.</param>
    /// <returns>Whether the stack landed and no branch was left behind; for a preview, whether it could land.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="say"/> is <see langword="null"/>.</exception>
    /// <exception cref="ForgeException">The forge refuses a read or does not answer.</exception>
    /// <exception cref="GitCommandException">The clone cannot be read.</exception>
    public async Task<bool> Land(long top, TrainOptions options, bool force, Action<string> say, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(say);
        var (layers, problem) = await Read(top, cancellationToken).ConfigureAwait(false);
        problem ??= layers.FirstOrDefault(static layer => !layer.Mergeable) is { } conflicting
            ? string.Create(CultureInfo.InvariantCulture, $"#{conflicting.Number} {conflicting.Head} conflicts with {conflicting.Base}; restack first.")
            : null;
        if (problem is not null)
        {
            say(problem);
            return false;
        }

        say($"stack of {layers.Count}: " + string.Join(" <- ", layers.Select(static layer => string.Create(CultureInfo.InvariantCulture, $"#{layer.Number}"))));
        if (!force)
        {
            say($"Preview only. With --force: build {CandidateDescription.Branch(_policy.CandidatePrefix, layers)} as {_policy.Trunk} plus one merge commit per layer, open a candidate pull request, wait for its checks, land it, and close the layers.");
            return true;
        }

        var journal = _journal ?? (_clone is null ? null : new TrainJournal(await _clone.CommonDirectory(cancellationToken).ConfigureAwait(false)));

        // WHY: the lock of the train. A running train closes a candidate that it did not open.
        using var held = journal?.TryLock();
        if (journal is not null && held is null)
        {
            say("A merge train is running on this clone and would close the candidate of the stack. Let it finish or stop it, then run the command again.");
            return false;
        }

        return await new StackLanding(_forge, _policy, _time, _delay, say).Land(layers, options, new Candidates(_forge, _git, _policy, say), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Rebases every layer of the stack onto the trunk and onto each other, signed with the key of the account, and pushes all
    /// branches in one atomic push. Nothing changes unless <paramref name="force"/> is set.
    /// </summary>
    /// <param name="top">The number of the highest pull request of the stack.</param>
    /// <param name="oldBase">The commit that the lowest layer was built on when the trunk no longer contains it, such as the tip of a parent that landed as a squash; otherwise <see langword="null"/>.</param>
    /// <param name="force">Whether to act; without it the plan is only described.</param>
    /// <param name="say">Receives one line for everything that happens.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>Whether the stack is rebased on the forge; for a preview, whether there is a stack.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="say"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="oldBase"/> is not a full Git object ID.</exception>
    /// <exception cref="ForgeException">The forge refuses a read or does not answer.</exception>
    /// <exception cref="GitCommandException"><c>git</c> fails outside a rebase conflict.</exception>
    /// <exception cref="InvalidOperationException">The stack has no clone.</exception>
    public async Task<bool> Restack(long top, string? oldBase, bool force, Action<string> say, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(say);

        // WHY: the value becomes an argument of git, so it is a full object ID and can never be read as an option.
        if (oldBase is not null && !(oldBase.Length is 40 or 64 && oldBase.All(static character => char.IsAsciiHexDigitLower(character))))
        {
            throw new ArgumentException("The old base must be a full Git object ID.", nameof(oldBase));
        }

        var stackGit = _stackGit ?? throw new InvalidOperationException("The stack has no clone to rebase in.");
        var (layers, problem) = await Read(top, cancellationToken).ConfigureAwait(false);
        problem ??= layers.FirstOrDefault(static layer => TrainGit.IsBranchless(layer.Head)) is { } branchless
            ? string.Create(CultureInfo.InvariantCulture, $"#{branchless.Number} has no branch on the forge, so nothing can be stacked on it or restacked.")
            : null;
        if (problem is not null)
        {
            say(problem);
            return false;
        }

        if (!force)
        {
            foreach (var layer in layers)
            {
                say(string.Create(CultureInfo.InvariantCulture, $"would rebase #{layer.Number} {layer.Head} onto {(layer.Base == _policy.Trunk ? $"{_policy.Remote}/{_policy.Trunk}" : layer.Base)}"));
            }

            say("Preview only; nothing was rebased or pushed. Pass --force to restack.");
            return true;
        }

        return await stackGit.Restack(layers, oldBase, say, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Pushes the branches of a stack and opens a pull request for each branch that has none: the first targets the trunk and
    /// each other the branch before it. Title and description come from the newest commit of the branch. Nothing changes
    /// unless <paramref name="force"/> is set.
    /// </summary>
    /// <param name="branches">The local branches, bottom first.</param>
    /// <param name="force">Whether to act; without it the plan is only described.</param>
    /// <param name="say">Receives one line for everything that happens.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>Whether every branch has a pull request; for a preview, <see langword="true"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="branches"/> or <paramref name="say"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="branches"/> is empty, repeats a branch, or names the trunk.</exception>
    /// <exception cref="ForgeException">The forge refuses a request or does not answer.</exception>
    /// <exception cref="GitCommandException">A branch does not exist, or the remote refuses the push.</exception>
    /// <exception cref="InvalidOperationException">The stack has no clone.</exception>
    public async Task<bool> Submit(IReadOnlyList<string> branches, bool force, Action<string> say, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(branches);
        ArgumentNullException.ThrowIfNull(say);
        var stackGit = _stackGit ?? throw new InvalidOperationException("The stack has no clone to push from.");
        return await StackSubmission.Submit(_forge, stackGit, _policy.Trunk, branches, (force, say), cancellationToken).ConfigureAwait(false);
    }

    private async Task<(IReadOnlyList<QueuedPullRequest> Layers, string? Problem)> Read(long top, CancellationToken cancellationToken)
    {
        var rows = await new QueueSurvey(_forge, _policy).Read(new Dictionary<long, string>(), cancellationToken).ConfigureAwait(false);

        // WHY: a pull request from another repository is no layer and no parent, so its head cannot join a stack by its name.
        // A draft of this repository is a layer, and one draft holds the whole stack.
        if (rows.FirstOrDefault(row => row.Number == top) is { Refused: { } refused })
        {
            return ([], string.Create(CultureInfo.InvariantCulture, $"#{top} is left alone: {refused}"));
        }

        var (layers, problem) = StackRelation.Chain([.. rows.Where(static row => row.Refused is null || row.Parked)], top, _policy.Trunk);
        return layers.FirstOrDefault(static layer => layer.Refused is not null) is { } held
            ? ([], string.Create(CultureInfo.InvariantCulture, $"#{held.Number} {held.Head} is left alone, so the stack cannot land or be rebased: {held.Refused}"))
            : (layers, problem);
    }
}
