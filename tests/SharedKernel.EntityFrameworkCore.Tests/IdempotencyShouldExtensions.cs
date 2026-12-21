using SharedKernel.Idempotency;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Named expectations on idempotency entries and start results.</summary>
internal static class IdempotencyShouldExtensions
{
    /// <summary>Asserts that the entry exists, is still only started and records the given start time.</summary>
    public static void ShouldBeStartedAt(this IdempotencyEntry? entry, DateTimeOffset startedAt)
    {
        var existing = entry.ShouldNotBeNull();
        existing.State.ShouldBe(IdempotencyEntryState.Started);
        existing.StartedAt.ShouldBe(startedAt);
    }

    /// <summary>Asserts that the start was refused because an entry exists, and returns that entry.</summary>
    public static IdempotencyEntry ShouldBeDuplicate(this IdempotencyStartResult result)
    {
        result.Started.ShouldBeFalse();
        return result.ExistingEntry.ShouldNotBeNull();
    }
}
