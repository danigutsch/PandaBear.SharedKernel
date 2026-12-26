using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>One run of the train: what it remembers between rounds, and the rounds.</summary>
internal sealed class TrainSession(TrainParts train, TrainOptions options, Action<string> say, TrainJournal? journal)
{
    private static readonly TimeSpan AfterMerge = TimeSpan.FromSeconds(5);
    private readonly HashSet<long> _refusedSaid = [];

    private readonly Candidates _candidates = new(train.Forge, train.Git, train.Policy, say);
    private TrainParks? _parks;
    private TrainResyncs? _resyncs;
    private readonly HashSet<long> _resynced = [];
    private readonly HashSet<long> _culprits = [];
    private readonly DateTimeOffset _deadline = train.Time.GetUtcNow() + options.Duration;
    private Candidate? _candidate;
    private IReadOnlyList<long>? _suspects;
    private IReadOnlyList<long> _waitingHalf = [];
    private (HashSet<long> Seen, DateTimeOffset Since)? _standing;
    private int _retried;
    private bool _gaveUp;

    private TrainParks Parks => _parks ??= new TrainParks(say);

    private TrainResyncs Resyncs => _resyncs ??= new TrainResyncs(train, Parks, say);

    /// <summary>Gets the numbers that the last round left waiting.</summary>
    public IReadOnlyList<long> Waiting { get; private set; } = [];

    /// <summary>Runs rounds until the queue is clear, the time is up, or the forge stays unreachable.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<TrainResult> Drive(CancellationToken cancellationToken)
    {
        var finished = false;
        while (!finished && !_gaveUp && train.Time.GetUtcNow() < _deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            finished = await Round(cancellationToken).ConfigureAwait(false);
        }

        if (!finished && !_gaveUp)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"deadline reached with the queue still open (forge hiccups retried: {_retried})"));
        }

        return new TrainResult(finished, new Dictionary<long, string>(Parks.Reasons), new Dictionary<long, string>(_candidates.Stranded));
    }

    // Returns whether the queue is clear and the train may end.
    private async Task<bool> Round(CancellationToken cancellationToken)
    {
        IReadOnlyList<QueuedPullRequest> rows;
        try
        {
            rows = await new QueueSurvey(train.Forge, train.Policy).Read(Parks.Heads(), cancellationToken).ConfigureAwait(false);
        }
        catch (ForgeException exception)
        {
            await Hiccup(exception, "reading the queue", cancellationToken).ConfigureAwait(false);
            return false;
        }

        foreach (var refused in rows.Where(row => row.Refused is not null && _refusedSaid.Add(row.Number)))
        {
            say(string.Create(CultureInfo.InvariantCulture, $"#{refused.Number} is left alone: {refused.Refused}"));
        }

        // WHY: from here on a refused pull request does not exist for the train, so nothing below can act on its head name.
        rows = Resyncs.HoldDuplicates([.. rows.Where(static row => row.Refused is null || row.Parked)]);
        Unpark(rows);
        if (await DropStale(rows, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (_candidate is { } candidate)
        {
            var mine = rows.FirstOrDefault(row => row.Number == candidate.Number);
            rows = [.. rows.Where(row => row.Number != candidate.Number)];
            if (await JudgeCandidate(candidate, mine, rows, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }

        var active = rows.Where(static row => !row.Parked).ToArray();
        Waiting = [.. active.Select(static row => row.Number)];
        if (active.Length == 0)
        {
            // WHY: a queue of nothing but parked pull requests is clear. Only a new head changes their verdict.
            say(string.Create(CultureInfo.InvariantCulture, $"queue clear (parked: [{TrainText.Numbers(Parks.Reasons.Keys)}], forge hiccups retried: {_retried})"));
            if (!options.Watch)
            {
                return true;
            }

            await train.Delay(options.Interval, cancellationToken).ConfigureAwait(false);
            return false;
        }

        await Act(rows, Plan(rows, active), cancellationToken).ConfigureAwait(false);
        return false;
    }

    private QueueStep Plan(IReadOnlyList<QueuedPullRequest> rows, QueuedPullRequest[] active)
    {
        var now = train.Time.GetUtcNow();
        var seen = active.Select(static row => row.Number).ToHashSet();
        if (_standing is not { } standing || !standing.Seen.SetEquals(seen))
        {
            _standing = (seen, now);
        }

        var waited = now - _standing.Value.Since >= train.Policy.BatchWait;
        return QueuePlanner.Plan(rows, train.Policy, new QueueMemory(_resynced, _suspects?.ToHashSet(), _culprits, waited));
    }

    private async Task Act(IReadOnlyList<QueuedPullRequest> rows, QueueStep step, CancellationToken cancellationToken)
    {
        if (step.Merge is [var ready])
        {
            await Merge(ready, cancellationToken).ConfigureAwait(false);
            Announce(rows, step);
            await train.Delay(AfterMerge, cancellationToken).ConfigureAwait(false);
            return;
        }

        foreach (var (row, why) in step.Park)
        {
            Parks.Park(row, why);
        }

        if (step.Batch.Count > 0)
        {
            _candidate = await _candidates.Start(step.Batch, allOrNothing: false, cancellationToken).ConfigureAwait(false);
            Announce(rows, step);
            if (_candidate is null)
            {
                // WHY: the members that did not become a candidate are not batched again in this run, so the queue moves one at a time.
                _culprits.UnionWith(step.Batch.Select(static row => row.Number));
                await train.Delay(options.Interval, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (step.Sync is { } sync)
        {
            await Sync(sync, cancellationToken).ConfigureAwait(false);
        }
        else if (step.Park.Count == 0)
        {
            say("waiting on rounds: " + string.Join(' ', rows.Where(static row => !row.Parked).Select(static row => string.Create(CultureInfo.InvariantCulture, $"#{row.Number}({TrainText.Of(row.Status)},{row.Behind}b)"))));
        }

        Announce(rows, step);
        await train.Delay(options.Interval, cancellationToken).ConfigureAwait(false);
    }

    private void Unpark(IReadOnlyList<QueuedPullRequest> rows)
    {
        // WHY: a parked pull request that is judged again has a new head, so the verdict and what was counted against it are spent.
        foreach (var row in rows.Where(row => !row.Parked && Parks.Forget(row.Number)))
        {
            _resynced.Remove(row.Number);
            Resyncs.Forget(row.Number);
        }
    }

    private async Task<bool> DropStale(IReadOnlyList<QueuedPullRequest> rows, CancellationToken cancellationToken)
    {
        // WHY: the lock means no other train runs, so a candidate that this run did not open was left behind. Judged as an ordinary pull request, it would land members that nobody tracks.
        var stale = rows.Where(row => row.Head.StartsWith(train.Policy.CandidatePrefix, StringComparison.Ordinal) && row.Number != _candidate?.Number).ToArray();
        foreach (var row in stale)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"candidate #{row.Number} {row.Head}: left behind by an earlier train, closing"));
            await _candidates.Drop(row.Number, row.Head, cancellationToken).ConfigureAwait(false);
        }

        return stale.Length > 0;
    }

    // Returns whether the round is over.
    private async Task<bool> JudgeCandidate(Candidate candidate, QueuedPullRequest? mine, IReadOnlyList<QueuedPullRequest> rows, CancellationToken cancellationToken)
    {
        _candidate = null;
        if (mine is null)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number} is no longer open; reading the queue again"));
            return false;
        }

        if (mine is { Status: CheckState.Success, Mergeable: true, Behind: 0 })
        {
            if (!await _candidates.Land(candidate, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            NextHalf();
            await train.Delay(AfterMerge, cancellationToken).ConfigureAwait(false);
        }
        else if (mine.Status == CheckState.Failure)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number} is RED with {candidate.Members.Count} members; halving"));
            await _candidates.Drop(candidate.Number, candidate.Branch, cancellationToken).ConfigureAwait(false);
            (_suspects, _waitingHalf) = QueuePlanner.Narrow([.. candidate.Members.Select(static member => member.Number)]);
            if (_suspects.Count < 2)
            {
                // WHY: a half of one is the answer. It goes back to the one-at-a-time path, where its own round parks it.
                _culprits.UnionWith(_suspects);
                NextHalf();
            }
        }
        else if (!mine.Mergeable || mine.Behind > 0)
        {
            // WHY: rebuilt and never bisected. A candidate on a base that has moved is no evidence against any member.
            say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number}: {train.Policy.Trunk} moved under it, rebuilding"));
            await _candidates.Drop(candidate.Number, candidate.Branch, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            _candidate = candidate;
            Announce(rows, QueueStep.Idle);
            say(string.Create(CultureInfo.InvariantCulture, $"waiting on candidate #{candidate.Number} ({TrainText.Of(mine.Status)})"));
            await train.Delay(options.Interval, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private void NextHalf()
    {
        _suspects = _waitingHalf.Count > 1 ? _waitingHalf : null;
        _waitingHalf = [];
    }

    private async Task Merge(QueuedPullRequest row, CancellationToken cancellationToken)
    {
        if (await new TrainMerge(train, Parks, _candidates, say).Merge(row, cancellationToken).ConfigureAwait(false) is { } unread)
        {
            await Hiccup(unread, string.Create(CultureInfo.InvariantCulture, $"reading #{row.Number} back"), CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task Sync(QueuedPullRequest row, CancellationToken cancellationToken)
    {
        if (row.Status == CheckState.Contradicted)
        {
            _resynced.Add(row.Number);
        }

        await Resyncs.Sync(row, cancellationToken).ConfigureAwait(false);
    }

    private async Task Hiccup(ForgeException exception, string doing, CancellationToken cancellationToken)
    {
        if (!exception.IsTransient)
        {
            // WHY: an answer about the request does not change when it is asked again, and retrying would hide the reason.
            say($"GAVE UP {doing}, the forge answered about the request: {exception.Message}");
            _gaveUp = true;
            return;
        }

        _retried++;
        say($"forge hiccup {doing}: {exception.Message}");
        await train.Delay(options.Interval, cancellationToken).ConfigureAwait(false);
    }

    private void Announce(IReadOnlyList<QueuedPullRequest> rows, QueueStep step) =>
        journal?.Publish(TrainRoundSnapshot.Create((_deadline, train.Time.GetUtcNow()), rows, step, _candidate, Parks, _candidates.Stranded));
}
