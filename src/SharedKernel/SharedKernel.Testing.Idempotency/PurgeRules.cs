using SharedKernel.Idempotency;

namespace SharedKernel.Testing.Idempotency;

/// <summary>The argument rules and selection predicates of a purge of the in-memory store.</summary>
internal static class PurgeRules
{
    private const int MaxRetentionOwnerLength = 128;

    /// <summary>Validates the arguments of a purge and returns the trimmed set of held retention owners.</summary>
    /// <exception cref="ArgumentNullException">An owner is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The batch size is not positive.</exception>
    /// <exception cref="ArgumentException">A prefix is empty or blank, or an owner key is not valid.</exception>
    internal static HashSet<string> Validate(IReadOnlyCollection<string> heldRetentionOwners, int batchSize, string? ownerTrackedScopePrefix, string? scopePrefix)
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

        return held;
    }

    /// <summary>Returns whether the entry was last touched before the cutoff, or at it when the cutoff is inclusive.</summary>
    internal static bool IsExpired(IdempotencyEntry entry, DateTimeOffset cutoff, bool inclusiveCutoff)
    {
        var touched = entry.CompletedAt ?? entry.StartedAt;
        return inclusiveCutoff ? touched <= cutoff : touched < cutoff;
    }

    /// <summary>Returns whether the entry has no retention owner although its scope prefix is tracked by owner.</summary>
    internal static bool IsUnattributed(IdempotencyEntry entry, string? ownerTrackedScopePrefix) =>
        entry.RetentionOwner is null
        && ownerTrackedScopePrefix is not null
        && entry.Operation.Scope.Value.StartsWith(ownerTrackedScopePrefix, StringComparison.Ordinal);

    private static bool IsOwnerIdentifier(string value) =>
        value.Length is > 0 and <= MaxRetentionOwnerLength
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or ':' or '-');
}
