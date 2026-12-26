using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Forge;

/// <summary>
/// Drives the open pull requests of a repository to merged. One pull request lands per round; behind branches are judged
/// together as a candidate or re-synced one at a time; what needs a person is parked, and judged again when its head moves.
/// One train runs per clone.
/// </summary>
public sealed class MergeTrain
{
    private readonly TrainParts _parts;
    private readonly GitClone? _clone;
    private readonly TrainJournal? _journal;

    /// <summary>Creates the train of the clone at <paramref name="root"/>.</summary>
    /// <param name="forge">The forge that hosts the repository.</param>
    /// <param name="root">A directory of the clone, whose worktrees hold the branches to re-sync.</param>
    /// <param name="policy">The rules of the repository.</param>
    /// <exception cref="ArgumentNullException"><paramref name="forge"/> or <paramref name="policy"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank.</exception>
    public MergeTrain(IPullRequestForge forge, string root, TrainPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(forge);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(policy);
        _clone = new GitClone(root, PathExecutableResolver.Default);
        _parts = new TrainParts(
            forge,
            new TrainGit(_clone, policy),
            policy,
            TimeProvider.System,
            static async (time, cancellationToken) => await Task.Delay(time, TimeProvider.System, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Creates a train with its Git work, clock, pauses and journal replaced.</summary>
    internal MergeTrain(IPullRequestForge forge, ITrainGit git, TrainPolicy policy, TimeProvider time, Func<TimeSpan, CancellationToken, Task> delay, TrainJournal? journal)
    {
        _parts = new TrainParts(forge, git, policy, time, delay);
        _journal = journal;
    }

    /// <summary>Reads the queue and describes what the first round of a train would do, without changing anything.</summary>
    /// <param name="cancellationToken">The token that cancels the reading.</param>
    /// <returns>One line per pull request, then one line per action.</returns>
    /// <exception cref="ForgeException">The forge refuses a request or does not answer.</exception>
    public async Task<IReadOnlyList<string>> Preview(CancellationToken cancellationToken)
    {
        return await TrainPreview.Describe(_parts.Forge, _parts.Policy, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs the train until the queue is clear or the time is up. When another train holds the lock of the clone, this call
    /// reports on that train instead and starts nothing.
    /// </summary>
    /// <param name="options">How long and how often to work.</param>
    /// <param name="say">Receives one line for everything that happens.</param>
    /// <param name="cancellationToken">The token that stops the train between two steps.</param>
    /// <returns>How the train ended.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="say"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitCommandException">The clone cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<TrainResult> Run(TrainOptions options, Action<string> say, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(say);
        var journal = await Journal(cancellationToken).ConfigureAwait(false);
        using var held = journal?.TryLock();
        if (journal is not null && held is null)
        {
            return await new RunningTrainReport(_clone, _parts.Time).Say(journal, say, cancellationToken).ConfigureAwait(false);
        }

        if (journal?.ReadEnd() is { QueueEmptied: false, Queue.Count: > 0 } last)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"the last train ended {(int)(_parts.Time.GetUtcNow() - last.Ended).TotalMinutes}m ago with {last.Queue.Count} pull request(s) still queued: {string.Join(", ", last.Queue.Select(static number => string.Create(CultureInfo.InvariantCulture, $"#{number}")))}"));
        }

        var session = new TrainSession(_parts, options, say, journal);
        var result = await session.Drive(cancellationToken).ConfigureAwait(false);
        journal?.RecordEnd(new TrainEnd(Environment.ProcessId, _parts.Time.GetUtcNow(), result.QueueEmptied, session.Waiting));
        say(string.Create(CultureInfo.InvariantCulture, $"FINISHED parked=[{TrainText.Numbers(result.Parked.Keys)}] stranded=[{TrainText.Numbers(result.Stranded.Keys)}] queue_emptied={result.QueueEmptied}"));
        return result;
    }

    /// <summary>
    /// Lands one pull request now. It must be mergeable and must not be stacked on another open pull request; its checks must
    /// have succeeded unless <paramref name="ignoreChecks"/> is set, which never overrides a conflict.
    /// </summary>
    /// <param name="number">The number of the pull request.</param>
    /// <param name="ignoreChecks">Whether to land it although its checks have not succeeded.</param>
    /// <param name="force">Whether to act; without it the call only says whether the pull request would land.</param>
    /// <param name="say">Receives one line for everything that happens.</param>
    /// <param name="cancellationToken">The token that cancels the requests.</param>
    /// <returns>Whether the pull request landed; for a preview, whether it would be sent to the forge.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="say"/> is <see langword="null"/>.</exception>
    /// <exception cref="ForgeException">The forge refuses a read or does not answer.</exception>
    public async Task<bool> LandOne(long number, bool ignoreChecks, bool force, Action<string> say, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(say);
        return await SingleLanding.Land(_parts, number, (ignoreChecks, force), say, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reports whether a train holds the lock of this clone.</summary>
    /// <param name="cancellationToken">The token that cancels the reading.</param>
    /// <exception cref="GitCommandException">The clone cannot be read.</exception>
    public async Task<bool> IsRunning(CancellationToken cancellationToken)
    {
        var journal = await Journal(cancellationToken).ConfigureAwait(false);
        using var held = journal?.TryLock();
        return journal is not null && held is null;
    }

    /// <summary>Returns the file that a detached train of this clone writes its lines to.</summary>
    /// <param name="cancellationToken">The token that cancels the reading.</param>
    /// <exception cref="GitCommandException">The clone cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The train has no clone.</exception>
    public async Task<string> LogPath(CancellationToken cancellationToken)
    {
        var journal = await Journal(cancellationToken).ConfigureAwait(false);
        return journal?.LogPath ?? throw new InvalidOperationException("The train has no clone to keep a log in.");
    }

    private async Task<TrainJournal?> Journal(CancellationToken cancellationToken) =>
        _journal ?? (_clone is null ? null : new TrainJournal(await _clone.CommonDirectory(cancellationToken).ConfigureAwait(false)));
}
