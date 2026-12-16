using SharedKernel.Idempotency;

namespace SharedKernel.Testing.Idempotency;

/// <summary>The arguments of one purge of the in-memory store.</summary>
/// <param name="Cutoff">The time before which entries have expired.</param>
/// <param name="OwnerTrackedScopePrefix">The scope prefix whose entries must name a retention owner, or <see langword="null"/>.</param>
/// <param name="HeldRetentionOwners">The retention owners whose entries are kept.</param>
/// <param name="BatchSize">The most entries to remove.</param>
/// <param name="Guard">Returns the owners that still hold entries, or <see langword="null"/> for none.</param>
/// <param name="Report">Receives the removed entries, or <see langword="null"/>.</param>
/// <param name="ScopePrefix">Restricts the purge to scopes with this prefix, or <see langword="null"/>.</param>
/// <param name="InclusiveCutoff">Whether an entry touched exactly at the cutoff has expired.</param>
internal sealed record PurgeRequest(
    DateTimeOffset Cutoff,
    string? OwnerTrackedScopePrefix,
    IReadOnlyCollection<string> HeldRetentionOwners,
    int BatchSize,
    Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? Guard,
    Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask>? Report,
    string? ScopePrefix,
    bool InclusiveCutoff);
