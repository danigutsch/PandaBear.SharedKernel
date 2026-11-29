namespace SharedKernel.Idempotency.Tests;

/// <summary>Verifies how an existing counting-only store behaves through the additive reporting purge contract.</summary>
public sealed class IIdempotencyRetentionStoreReportingTests
{
    private static readonly DateTimeOffset Cutoff = new(2026, 11, 22, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Existing_store_keeps_its_counting_purge_and_explicitly_rejects_a_strict_reporting_purge()
    {
        // Arrange
        IIdempotencyRetentionStore store = new StrictIdempotencyRetentionStore();
        var ct = TestContext.Current.CancellationToken;
        var reports = new List<IReadOnlyList<IdempotencyPurgedEntry>>();
        Func<Task> reporting = async () => await store.PurgeExpiredReporting(Cutoff, null, [], 10, (entries, _) =>
        {
            reports.Add(entries);
            return ValueTask.CompletedTask;
        }, ct);

        // Act
        var counted = await store.PurgeExpired(Cutoff, null, [], 10, ct);
        var exception = await reporting.ShouldThrow<NotSupportedException>();

        // Assert
        counted.Purged.ShouldBe(1L, "the counting purge of an existing store must keep working");
        exception.Message.ShouldContain("does not report purged entries", StringComparison.Ordinal);
        reports.ShouldBeEmpty("a store that cannot report must not call the report");
    }

    [Fact]
    public async Task Existing_store_explicitly_rejects_an_inclusive_reporting_purge()
    {
        // Arrange
        IIdempotencyRetentionStore store = new StrictIdempotencyRetentionStore();
        var ct = TestContext.Current.CancellationToken;
        var reports = new List<IReadOnlyList<IdempotencyPurgedEntry>>();
        Func<Task> reporting = async () => await store.PurgeExpiredThroughReporting(Cutoff, null, [], 10, (entries, _) =>
        {
            reports.Add(entries);
            return ValueTask.CompletedTask;
        }, ct);

        // Act
        var exception = await reporting.ShouldThrow<NotSupportedException>();

        // Assert
        exception.Message.ShouldContain(nameof(StrictIdempotencyRetentionStore), StringComparison.Ordinal);
        reports.ShouldBeEmpty("a store that cannot report must not call the report");
    }

    [Fact]
    public void Purged_entry_compares_by_its_stored_values()
    {
        // Arrange
        var startedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var first = new IdempotencyPurgedEntry("documents.signed.v1", "key-1", startedAt, startedAt.AddMinutes(1), "document-7");

        // Act
        var same = first with { };
        var otherKey = first with { Key = "key-2" };

        // Assert
        same.ShouldBe(first);
        otherKey.ShouldNotBe(first, "the key identifies the entry inside its scope");
    }
}
