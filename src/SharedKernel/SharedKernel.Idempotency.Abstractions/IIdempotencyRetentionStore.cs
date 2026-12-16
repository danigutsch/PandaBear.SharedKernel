namespace SharedKernel.Idempotency;

/// <summary>
/// Purges expired idempotency entries while retaining the entries that a hold or a missing retention owner protects.
/// Stores implement it in addition to <see cref="IIdempotencyStore" /> and implement every purge; retention periods, the
/// held owner keys and the choice of owner-tracked scopes stay with the host.
/// </summary>
public interface IIdempotencyRetentionStore
{
    /// <summary>
    /// Deletes one bounded batch of expired entries, oldest first, and keeps the entries of held owners and, in owner-tracked
    /// scopes, the entries without an owner.
    /// </summary>
    /// <remarks>
    /// The held owners are fixed before the call. A hold placed after the host computed them is not seen, so a host whose holds
    /// can change while a purge runs uses the overload with a guard, which checks the selected batch itself.
    /// </remarks>
    /// <param name="cutoff">Entries last touched before this time are expired. The last touch is the completion time, or the start time when the entry never completed.</param>
    /// <param name="ownerTrackedScopePrefix">
    /// The prefix of the scopes whose entries must carry a retention owner, or <see langword="null" /> when no scope is owner-tracked.
    /// Inside these scopes an expired entry without an owner is retained and counted as unattributed; outside them it is purged.
    /// </param>
    /// <param name="heldRetentionOwners">The owner keys to keep. An expired entry with one of these owners is not selected and is counted as held, in every scope.</param>
    /// <param name="batchSize">The maximum number of entries to delete; it must be positive.</param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <param name="scopePrefix">
    /// Limits the purge to entries whose scope starts with this prefix, or <see langword="null" /> to cover every scope of the table.
    /// Entries outside the prefix are never read, counted or deleted, so a host that shares the table between features
    /// passes the prefix of its own scopes. It cannot be empty or whitespace.
    /// </param>
    /// <returns>The number of entries the batch deleted, plus the expired entries kept because of a held owner or a missing owner.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="heldRetentionOwners" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is not positive.</exception>
    /// <exception cref="ArgumentException">A prefix is empty or whitespace, or an owner key is not a valid identifier.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    ValueTask<IdempotencyRetentionPurgeResult> PurgeExpired(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        CancellationToken ct,
        string? scopePrefix = null);

    /// <summary>
    /// Deletes one bounded batch of expired entries like the overload without a guard, and asks the host to confirm the selected
    /// batch first: the guard receives the owners of the selected rows and returns the ones to keep.
    /// </summary>
    /// <remarks>
    /// The store selects the batch with row locks in the transaction of the caller (or in a transaction of its own when none is open)
    /// and calls <paramref name="guard" /> exactly once with the distinct, non-null retention owners of the selected rows.
    /// It then deletes only the selected rows whose owner the guard did not return. The guard is not called when the batch has no owners.
    /// Entries without an owner in an owner-tracked scope are retained, counted as unattributed and never passed to the guard.
    /// If the guard throws or its token is cancelled, nothing is deleted and the exception propagates unchanged.
    /// <see cref="IdempotencyRetentionPurgeResult.Held" /> counts the expired entries kept because their owner is in
    /// <paramref name="heldRetentionOwners" /> (every such entry of the table or scope prefix, not only the batch) plus the selected
    /// entries kept because the guard returned their owner.
    /// </remarks>
    /// <param name="cutoff">Entries last touched before this time are expired. The last touch is the completion time, or the start time when the entry never completed.</param>
    /// <param name="ownerTrackedScopePrefix">
    /// The prefix of the scopes whose entries must carry a retention owner, or <see langword="null" /> when no scope is owner-tracked.
    /// Inside these scopes an expired entry without an owner is retained and counted as unattributed; outside them it is purged.
    /// </param>
    /// <param name="heldRetentionOwners">The owner keys to keep. They only pre-filter the batch: an expired entry with one of these owners is not selected and is counted as held, in every scope. The guard decides for the rows that are selected.</param>
    /// <param name="batchSize">The maximum number of entries to select; it must be positive.</param>
    /// <param name="guard">
    /// Receives the distinct non-null retention owners of the selected batch and returns the subset that must be kept.
    /// It may return <see langword="null" /> or an empty set to keep none, and owners that are not in the batch are ignored.
    /// It runs while the selected rows are locked, so the host checks its holds under its own locks in the same transaction.
    /// </param>
    /// <param name="ct">A token that can cancel the operation. It is also passed to <paramref name="guard" />.</param>
    /// <param name="scopePrefix">
    /// Limits the purge to entries whose scope starts with this prefix, or <see langword="null" /> to cover every scope of the table.
    /// It cannot be empty or whitespace.
    /// </param>
    /// <returns>The number of entries the batch deleted, plus the expired entries kept because of a held owner, a guard decision or a missing owner.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="heldRetentionOwners" /> or <paramref name="guard" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is not positive.</exception>
    /// <exception cref="ArgumentException">A prefix is empty or whitespace, or an owner key is not a valid identifier.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    ValueTask<IdempotencyRetentionPurgeResult> PurgeExpired(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>> guard,
        CancellationToken ct,
        string? scopePrefix = null);

    /// <summary>Purges one bounded batch of entries last touched at or before the cutoff.</summary>
    /// <remarks>
    /// Selection, retention counts, scope restrictions, and the optional guard follow the same rules as
    /// <see cref="PurgeExpired(DateTimeOffset, string, IReadOnlyCollection{string}, int, Func{IReadOnlyCollection{string}, CancellationToken, ValueTask{IReadOnlySet{string}}}, CancellationToken, string)" />,
    /// with exact-cutoff entries included. The last touch is completion, or start when the entry never completed.
    /// </remarks>
    /// <param name="cutoff">The inclusive cutoff for selection and retention counts.</param>
    /// <param name="ownerTrackedScopePrefix">The prefix requiring a retention owner, or <see langword="null" /> for none.</param>
    /// <param name="heldRetentionOwners">The owner keys to retain before selecting the batch.</param>
    /// <param name="batchSize">The maximum number of entries to select. It must be positive.</param>
    /// <param name="ct">A token that can cancel the purge and the optional guard.</param>
    /// <param name="scopePrefix">The prefix limiting the entire purge, or <see langword="null" /> for every scope.</param>
    /// <param name="guard">An optional check that returns the owners to keep from the selected batch.</param>
    /// <returns>The deleted, held, and unattributed entry counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="heldRetentionOwners" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is not positive.</exception>
    /// <exception cref="ArgumentException">A prefix is invalid or an owner key is not a valid identifier.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    ValueTask<IdempotencyRetentionPurgeResult> PurgeExpiredThrough(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        CancellationToken ct,
        string? scopePrefix = null,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard = null);

    /// <summary>
    /// Purges one bounded batch of entries last touched before the cutoff, like
    /// <see cref="PurgeExpired(DateTimeOffset, string, IReadOnlyCollection{string}, int, Func{IReadOnlyCollection{string}, CancellationToken, ValueTask{IReadOnlySet{string}}}, CancellationToken, string)" />,
    /// and passes the entries it deleted to <paramref name="report" /> before the purge transaction ends.
    /// </summary>
    /// <remarks>
    /// Selection, retention counts, scope restrictions and the optional guard follow the same rules as the overloads that only count.
    /// The store calls <paramref name="report" /> once, after the delete and in the same transaction, with the entries the batch deleted:
    /// as many as <see cref="IdempotencyRetentionPurgeResult.Purged" /> and never more than <paramref name="batchSize" />, in the order the
    /// batch selected them. It does not call it when the batch deleted nothing. A host that records the removed entries in that
    /// transaction commits them with the delete or loses them with it; whatever it keeps outside the transaction stays provisional
    /// until the transaction commits. If <paramref name="report" /> throws or its token is cancelled, the exception propagates and the
    /// delete does not commit.
    /// </remarks>
    /// <param name="cutoff">Entries last touched before this time are expired. The last touch is the completion time, or the start time when the entry never completed.</param>
    /// <param name="ownerTrackedScopePrefix">The prefix requiring a retention owner, or <see langword="null" /> for none.</param>
    /// <param name="heldRetentionOwners">The owner keys to retain before selecting the batch.</param>
    /// <param name="batchSize">The maximum number of entries to select. It must be positive.</param>
    /// <param name="report">Receives the entries the batch deleted and the token of the purge.</param>
    /// <param name="ct">A token that can cancel the purge, the optional guard and <paramref name="report" />.</param>
    /// <param name="scopePrefix">The prefix limiting the entire purge, or <see langword="null" /> for every scope.</param>
    /// <param name="guard">An optional check that returns the owners to keep from the selected batch.</param>
    /// <returns>The deleted, held, and unattributed entry counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="heldRetentionOwners" /> or <paramref name="report" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is not positive.</exception>
    /// <exception cref="ArgumentException">A prefix is invalid or an owner key is not a valid identifier.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    ValueTask<IdempotencyRetentionPurgeResult> PurgeExpiredReporting(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask> report,
        CancellationToken ct,
        string? scopePrefix = null,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard = null);

    /// <summary>
    /// Purges one bounded batch of entries last touched at or before the cutoff, like
    /// <see cref="PurgeExpiredThrough(DateTimeOffset, string, IReadOnlyCollection{string}, int, CancellationToken, string, Func{IReadOnlyCollection{string}, CancellationToken, ValueTask{IReadOnlySet{string}}})" />,
    /// and passes the entries it deleted to <paramref name="report" /> before the purge transaction ends.
    /// </summary>
    /// <remarks>
    /// The report follows the rules of
    /// <see cref="PurgeExpiredReporting(DateTimeOffset, string, IReadOnlyCollection{string}, int, Func{IReadOnlyList{IdempotencyPurgedEntry}, CancellationToken, ValueTask}, CancellationToken, string, Func{IReadOnlyCollection{string}, CancellationToken, ValueTask{IReadOnlySet{string}}})" />,
    /// with exact-cutoff entries included in the selection and the retention counts.
    /// </remarks>
    /// <param name="cutoff">The inclusive cutoff for selection and retention counts.</param>
    /// <param name="ownerTrackedScopePrefix">The prefix requiring a retention owner, or <see langword="null" /> for none.</param>
    /// <param name="heldRetentionOwners">The owner keys to retain before selecting the batch.</param>
    /// <param name="batchSize">The maximum number of entries to select. It must be positive.</param>
    /// <param name="report">Receives the entries the batch deleted and the token of the purge.</param>
    /// <param name="ct">A token that can cancel the purge, the optional guard and <paramref name="report" />.</param>
    /// <param name="scopePrefix">The prefix limiting the entire purge, or <see langword="null" /> for every scope.</param>
    /// <param name="guard">An optional check that returns the owners to keep from the selected batch.</param>
    /// <returns>The deleted, held, and unattributed entry counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="heldRetentionOwners" /> or <paramref name="report" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is not positive.</exception>
    /// <exception cref="ArgumentException">A prefix is invalid or an owner key is not a valid identifier.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    ValueTask<IdempotencyRetentionPurgeResult> PurgeExpiredThroughReporting(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask> report,
        CancellationToken ct,
        string? scopePrefix = null,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard = null);

    /// <summary>Removes the entry of one operation, whatever its age, state or retention owner.</summary>
    /// <remarks>
    /// Use it when the host undoes the operation itself, for example when it rolls a replayed history back, so a later
    /// request with the same key starts a new operation. It does not consult holds or owners; the host decides whether the
    /// entry may go. The removal is committed by this call, like <see cref="IIdempotencyStore.Complete" />.
    /// </remarks>
    /// <param name="operation">The scope and key of the entry to remove.</param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns><see langword="true" /> when an entry existed and was removed; <see langword="false" /> when none existed, including when a concurrent caller removed it first.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    ValueTask<bool> Remove(IdempotencyOperation operation, CancellationToken ct);
}
