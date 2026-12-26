using System.Globalization;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Git work that only records what it was asked to do: every candidate builds with all its members, and every re-sync succeeds.</summary>
internal sealed class FakeTrainGit : ITrainGit
{
    /// <summary>Gets what was asked, in order.</summary>
    public List<string> Calls { get; } = [];

    /// <inheritdoc />
    public Task<CandidateBuild> BuildCandidate(string branch, IReadOnlyList<QueuedPullRequest> members, bool allOrNothing, CancellationToken cancellationToken)
    {
        Calls.Add($"build {branch}{(allOrNothing ? " all-or-nothing" : string.Empty)}");
        return Task.FromResult(new CandidateBuild(branch, FakeForge.CandidateSha, members, []));
    }

    /// <summary>Gets or sets what the forge does when a re-sync pushes.</summary>
    public Action? OnSync { get; set; }

    /// <inheritdoc />
    public Task<SyncOutcome> Sync(QueuedPullRequest row, CancellationToken cancellationToken)
    {
        Calls.Add(string.Create(CultureInfo.InvariantCulture, $"sync #{row.Number}"));
        OnSync?.Invoke();
        return Task.FromResult(new SyncOutcome(null, null, "pushed" + row.Sha));
    }
}
