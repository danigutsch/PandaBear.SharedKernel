using SharedKernel.Idempotency;

namespace SharedKernel.Testing.Idempotency;

/// <content>The retention surface: purges and removal with the selection rules of a durable store.</content>
public sealed partial class InMemoryIdempotencyStore
{
    private const int MaxRetentionOwnerLength = 128;

    /// <inheritdoc />
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeExpired(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        CancellationToken ct,
        string? scopePrefix = null) =>
        await Purge(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard: null, report: null, scopePrefix, inclusiveCutoff: false, ct).ConfigureAwait(false);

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
        return await Purge(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, report: null, scopePrefix, inclusiveCutoff: false, ct).ConfigureAwait(false);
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
        await Purge(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, report: null, scopePrefix, inclusiveCutoff: true, ct).ConfigureAwait(false);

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
        return await Purge(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, report, scopePrefix, inclusiveCutoff: false, ct).ConfigureAwait(false);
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
        return await Purge(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, report, scopePrefix, inclusiveCutoff: true, ct).ConfigureAwait(false);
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

    private async ValueTask<IdempotencyRetentionPurgeResult> Purge(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        IReadOnlyCollection<string> heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard,
        Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask>? report,
        string? scopePrefix,
        bool inclusiveCutoff,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(heldRetentionOwners);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        if (ownerTrackedScopePrefix is { Length: 0 })
        {
            throw new ArgumentException("The owner-tracked scope prefix cannot be empty.", nameof(ownerTrackedScopePrefix));
        }

        if (scopePrefix is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(scopePrefix);
        }

        var held = new HashSet<string>(StringComparer.Ordinal);
        foreach (var owner in heldRetentionOwners)
        {
            ArgumentNullException.ThrowIfNull(owner, nameof(heldRetentionOwners));
            var trimmed = owner.Trim();
            if (!IsOwnerIdentifier(trimmed))
            {
                throw new ArgumentException(
                    "An owner key must be 1 to 128 ASCII letters, digits or the characters . _ : -.",
                    nameof(heldRetentionOwners));
            }

            _ = held.Add(trimmed);
        }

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
                .Where(entry => IsExpired(entry, cutoff, inclusiveCutoff)
                    && (scopePrefix is null || entry.Operation.Scope.Value.StartsWith(scopePrefix, StringComparison.Ordinal)))
                .ToList();
            heldCount = expired.Count(entry => entry.RetentionOwner is not null && held.Contains(entry.RetentionOwner));
            unattributed = expired.Count(entry => IsUnattributed(entry, ownerTrackedScopePrefix));
            selected = [.. expired
                .Where(entry => !(entry.RetentionOwner is not null && held.Contains(entry.RetentionOwner)) && !IsUnattributed(entry, ownerTrackedScopePrefix))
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

    private static bool IsExpired(IdempotencyEntry entry, DateTimeOffset cutoff, bool inclusiveCutoff)
    {
        var touched = entry.CompletedAt ?? entry.StartedAt;
        return inclusiveCutoff ? touched <= cutoff : touched < cutoff;
    }

    private static bool IsUnattributed(IdempotencyEntry entry, string? ownerTrackedScopePrefix) =>
        entry.RetentionOwner is null
        && ownerTrackedScopePrefix is not null
        && entry.Operation.Scope.Value.StartsWith(ownerTrackedScopePrefix, StringComparison.Ordinal);

    private static bool IsOwnerIdentifier(string value) =>
        value.Length is > 0 and <= MaxRetentionOwnerLength
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or ':' or '-');
}
