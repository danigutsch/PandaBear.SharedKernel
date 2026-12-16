using SharedKernel.Branding.Projection;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>An in-memory projection store whose staged changes become visible only on <see cref="Save" />.</summary>
internal sealed class InMemoryBrandingProjectionStore : IBrandingProjectionStore
{
    private readonly HashSet<Guid> inbox = [];
    private readonly List<Guid> stagedInbox = [];
    private BrandingProjectionState? stagedState;
    private bool hasStagedState;
    private BrandingProjectionRecovery? stagedRecovery;

    /// <summary>Gets the state the tests observe.</summary>
    public BrandingProjectionState? State { get; private set; }

    /// <summary>Gets the recovery the tests observe.</summary>
    public BrandingProjectionRecovery Recovery { get; private set; } = BrandingProjectionRecovery.Ready;

    /// <summary>Gets the entries the tests observe.</summary>
    public List<BrandingInboxEntry> Entries { get; } = [];

    /// <summary>Gets the audits the tests observe.</summary>
    public List<BrandingRecoveryAuditEntry> Audits { get; } = [];

    /// <summary>Gets the saves the tests observe.</summary>
    public int Saves { get; private set; }

    /// <summary>Get current for the tests.</summary>
    public Task<BrandingProjectionState?> GetCurrent(CancellationToken ct) => Task.FromResult(State);

    /// <summary>Was processed for the tests.</summary>
    public Task<bool> WasProcessed(Guid eventId, CancellationToken ct) => Task.FromResult(inbox.Contains(eventId));

    /// <summary>Replace for the tests.</summary>
    public void Replace(BrandingProjectionState state)
    {
        stagedState = state;
        hasStagedState = true;
    }

    /// <summary>Record for the tests.</summary>
    public void Record(BrandingInboxEntry entry)
    {
        Entries.Add(entry);
        stagedInbox.Add(entry.EventId);
    }

    /// <summary>Get recovery for the tests.</summary>
    public Task<BrandingProjectionRecovery> GetRecovery(CancellationToken ct) => Task.FromResult(Recovery);

    /// <summary>Is retired epoch for the tests.</summary>
    public Task<bool> IsRetiredEpoch(Guid sourceEpoch, CancellationToken ct) =>
        Task.FromResult(Audits.Any(audit => audit.Kind == BrandingRecoveryAuditKind.EpochTransition && audit.OldEpoch == sourceEpoch));

    /// <summary>Set recovery for the tests.</summary>
    public void SetRecovery(BrandingProjectionRecovery recovery) => stagedRecovery = recovery;

    /// <summary>Append audit for the tests.</summary>
    public void AppendAudit(BrandingRecoveryAuditEntry entry) => Audits.Add(entry);

    /// <summary>Save for the tests.</summary>
    public Task Save(CancellationToken ct)
    {
        Saves++;
        if (hasStagedState)
        {
            State = stagedState;
            hasStagedState = false;
        }

        if (stagedRecovery is not null)
        {
            Recovery = stagedRecovery;
            stagedRecovery = null;
        }

        foreach (var id in stagedInbox)
        {
            inbox.Add(id);
        }

        stagedInbox.Clear();
        return Task.CompletedTask;
    }
}
