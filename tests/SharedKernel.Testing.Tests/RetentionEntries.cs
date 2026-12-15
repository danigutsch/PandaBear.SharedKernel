using SharedKernel.Idempotency;
using SharedKernel.Testing.Idempotency;

namespace SharedKernel.Testing.Tests;

/// <summary>Seeds completed idempotency entries for the retention tests.</summary>
internal static class RetentionEntries
{
    /// <summary>Seeds a completed entry that was last touched at <paramref name="completedAt" />.</summary>
    public static void Seed(InMemoryIdempotencyStore store, string scope, string key, DateTimeOffset completedAt, string? owner = null) =>
        store.Seed(new IdempotencyEntry(
            new IdempotencyOperation(IdempotencyScope.From(scope), IdempotencyKey.From(key)),
            IdempotencyEntryState.Completed,
            completedAt.AddMinutes(-1),
            completedAt,
            ResultFingerprint: null)
        {
            RetentionOwner = owner,
        });
}
