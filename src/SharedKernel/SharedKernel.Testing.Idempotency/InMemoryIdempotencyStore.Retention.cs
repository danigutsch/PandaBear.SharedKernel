using SharedKernel.Idempotency;

namespace SharedKernel.Testing.Idempotency;

/// <content>The retention surface: purges and removal with the selection rules of a durable store.</content>
public sealed partial class InMemoryIdempotencyStore
{
    /// <inheritdoc />
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeExpired(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        CancellationToken ct,
        string? scopePrefix = null) =>
        await Purge(new PurgeRequest(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, null, null, scopePrefix, false), ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeExpired(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>> guard,
        CancellationToken ct,
        string? scopePrefix = null)
    {
        ArgumentNullException.ThrowIfNull(guard);
        return await Purge(new PurgeRequest(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, null, scopePrefix, false), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeExpiredThrough(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        CancellationToken ct,
        string? scopePrefix = null,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard = null) =>
        await Purge(new PurgeRequest(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, null, scopePrefix, true), ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeExpiredReporting(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask> report,
        CancellationToken ct,
        string? scopePrefix = null,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        return await Purge(new PurgeRequest(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, report, scopePrefix, false), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeExpiredThroughReporting(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask> report,
        CancellationToken ct,
        string? scopePrefix = null,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        return await Purge(new PurgeRequest(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, report, scopePrefix, true), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public ValueTask<bool> Remove(IdempotencyOperation operation, CancellationToken ct)
    {
        Begin(new RecordedIdempotencyCall(IdempotencyStoreOperation.Remove, operation, null, null, null, null, ct));
        lock (gate)
        {
            _ = forcedConflicts.Remove(operation);
            return ValueTask.FromResult(entries.Remove(operation));
        }
    }

    private async ValueTask<IdempotencyRetentionPurgeResult> Purge(PurgeRequest request, CancellationToken ct)
    {
        var (cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, report, scopePrefix, inclusiveCutoff) = request;
        var held = PurgeRules.Validate(heldRetentionOwners, batchSize, ownerTrackedScopePrefix, scopePrefix);

        Begin(new RecordedIdempotencyCall(
            IdempotencyStoreOperation.PurgeExpired,
            null,
            cutoff,
            null,
            null,
            null,
            ct));

        List<IdempotencyEntry> selected;
        long heldCount;
        long unattributed;
        lock (gate)
        {
            var expired = entries.Values
                .Where(entry => PurgeRules.IsExpired(entry, cutoff, inclusiveCutoff)
                    && (scopePrefix is null || entry.Operation.Scope.Value.StartsWith(scopePrefix, StringComparison.Ordinal)))
                .ToList();
            heldCount = expired.Count(entry => entry.RetentionOwner is not null && held.Contains(entry.RetentionOwner));
            unattributed = expired.Count(entry => PurgeRules.IsUnattributed(entry, ownerTrackedScopePrefix));
            selected = [.. expired
                .Where(entry => !(entry.RetentionOwner is not null && held.Contains(entry.RetentionOwner)) && !PurgeRules.IsUnattributed(entry, ownerTrackedScopePrefix))
                .OrderBy(entry => entry.CompletedAt ?? entry.StartedAt)
                .ThenBy(entry => entry.Operation.Scope.Value, StringComparer.Ordinal)
                .ThenBy(entry => entry.Operation.Key.Value, StringComparer.Ordinal)
                .Take(batchSize)];
        }

        var owners = selected.Select(static entry => entry.RetentionOwner).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        IReadOnlySet<string> guardHeld = new HashSet<string>(StringComparer.Ordinal);
        if (guard is not null && owners.Length > 0)
        {
            guardHeld = await guard(owners, ct).ConfigureAwait(false) ?? guardHeld;
        }

        var removed = selected.Where(entry => entry.RetentionOwner is null || !guardHeld.Contains(entry.RetentionOwner)).ToList();
        lock (gate)
        {
            foreach (var entry in removed)
            {
                _ = entries.Remove(entry.Operation);
                _ = forcedConflicts.Remove(entry.Operation);
            }
        }

        if (report is not null && removed.Count > 0)
        {
            await report(
                [.. removed.Select(entry => new IdempotencyPurgedEntry(
                    entry.Operation.Scope.Value,
                    entry.Operation.Key.Value,
                    entry.StartedAt,
                    entry.CompletedAt,
                    entry.RetentionOwner))],
                ct).ConfigureAwait(false);
        }

        return new IdempotencyRetentionPurgeResult(removed.Count, heldCount + (selected.Count - removed.Count), unattributed);
    }
}
