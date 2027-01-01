using SharedKernel.Idempotency;
using SharedKernel.Testing.Idempotency;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the retention surface of the in-memory idempotency store: purge selection, holds, guard, report and removal.</summary>
[TestScope(TestScope.Unit)]
public sealed class InMemoryIdempotencyRetentionStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyCollection<string> NoOwners = [];

    private readonly InMemoryIdempotencyStore store = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_purge_deletes_entries_touched_before_the_cutoff_oldest_first_up_to_the_batch_size()
    {
        // Arrange
        RetentionEntries.Seed(store, "a.scope", "k1", Now.AddDays(-3));
        RetentionEntries.Seed(store, "a.scope", "k2", Now.AddDays(-2));
        RetentionEntries.Seed(store, "a.scope", "k3", Now.AddDays(-1));

        // Act
        var result = await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, NoOwners, batchSize: 2, ct);

        // Assert
        result.ShouldBe(new IdempotencyRetentionPurgeResult(2, 0, 0));
        store.Entries.ShouldHaveSingleItem().Operation.Key.Value.ShouldBe("k3");
    }

    [Fact]
    public async Task The_cutoff_is_exclusive_unless_the_through_overload_is_used()
    {
        // Arrange
        RetentionEntries.Seed(store, "a.scope", "k1", Now);

        // Act
        var exclusive = await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, NoOwners, batchSize: 10, ct);
        var inclusive = await store.PurgeExpiredThrough(Now, ownerTrackedScopePrefix: null, NoOwners, batchSize: 10, ct);

        // Assert
        exclusive.Purged.ShouldBe(0);
        inclusive.Purged.ShouldBe(1);
    }

    [Fact]
    public async Task Held_owners_are_kept_and_counted()
    {
        // Arrange
        RetentionEntries.Seed(store, "a.scope", "k1", Now.AddDays(-1), owner: "booking-1");
        RetentionEntries.Seed(store, "a.scope", "k2", Now.AddDays(-1), owner: "booking-2");

        // Act
        var result = await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, ["booking-1"], batchSize: 10, ct);

        // Assert
        result.ShouldBe(new IdempotencyRetentionPurgeResult(1, 1, 0));
        store.Entries.ShouldHaveSingleItem().RetentionOwner.ShouldBe("booking-1");
    }

    [Fact]
    public async Task Entries_without_an_owner_in_an_owner_tracked_scope_are_kept_and_counted_as_unattributed()
    {
        // Arrange
        RetentionEntries.Seed(store, "tracked.scope", "k1", Now.AddDays(-1));
        RetentionEntries.Seed(store, "other.scope", "k2", Now.AddDays(-1));

        // Act
        var result = await store.PurgeExpired(Now, "tracked.", NoOwners, batchSize: 10, ct);

        // Assert
        result.ShouldBe(new IdempotencyRetentionPurgeResult(1, 0, 1));
        store.Entries.ShouldHaveSingleItem().Operation.Scope.Value.ShouldBe("tracked.scope");
    }

    [Fact]
    public async Task A_scope_prefix_limits_the_purge_to_its_own_scopes()
    {
        // Arrange
        RetentionEntries.Seed(store, "mine.scope", "k1", Now.AddDays(-1));
        RetentionEntries.Seed(store, "theirs.scope", "k2", Now.AddDays(-1));

        // Act
        var result = await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, NoOwners, batchSize: 10, ct, scopePrefix: "mine.");

        // Assert
        result.Purged.ShouldBe(1);
        store.Entries.ShouldHaveSingleItem().Operation.Scope.Value.ShouldBe("theirs.scope");
    }

    [Fact]
    public async Task The_guard_receives_the_owners_of_the_batch_and_the_owners_it_returns_are_kept()
    {
        // Arrange
        RetentionEntries.Seed(store, "a.scope", "k1", Now.AddDays(-1), owner: "booking-1");
        RetentionEntries.Seed(store, "a.scope", "k2", Now.AddDays(-1), owner: "booking-2");
        IReadOnlyCollection<string>? seen = null;

        // Act
        var result = await store.PurgeExpired(
            Now,
            ownerTrackedScopePrefix: null,
            NoOwners,
            batchSize: 10,
            (owners, _) =>
            {
                seen = owners;
                return ValueTask.FromResult<IReadOnlySet<string>>(new HashSet<string> { "booking-2" });
            },
            ct);

        // Assert
        seen.ShouldNotBeNull().Order().ToArray().ShouldBe(["booking-1", "booking-2"]);
        result.ShouldBe(new IdempotencyRetentionPurgeResult(1, 1, 0));
        store.Entries.ShouldHaveSingleItem().RetentionOwner.ShouldBe("booking-2");
    }

    [Fact]
    public async Task The_guard_is_not_called_when_the_batch_has_no_owners()
    {
        // Arrange
        RetentionEntries.Seed(store, "a.scope", "k1", Now.AddDays(-1));
        var called = false;

        // Act
        var result = await store.PurgeExpiredThrough(
            Now,
            ownerTrackedScopePrefix: null,
            NoOwners,
            batchSize: 10,
            ct,
            guard: (_, _) =>
            {
                called = true;
                return ValueTask.FromResult<IReadOnlySet<string>>(new HashSet<string>());
            });

        // Assert
        called.ShouldBeFalse();
        result.Purged.ShouldBe(1);
    }

    [Fact]
    public async Task A_reporting_purge_passes_the_deleted_entries_in_selection_order()
    {
        // Arrange
        RetentionEntries.Seed(store, "a.scope", "k2", Now.AddDays(-1));
        RetentionEntries.Seed(store, "a.scope", "k1", Now.AddDays(-2), owner: "booking-1");
        IReadOnlyList<IdempotencyPurgedEntry>? reported = null;

        // Act
        var result = await store.PurgeExpiredReporting(
            Now,
            ownerTrackedScopePrefix: null,
            NoOwners,
            batchSize: 10,
            (entries, _) =>
            {
                reported = entries;
                return ValueTask.CompletedTask;
            },
            ct);

        // Assert
        result.Purged.ShouldBe(2);
        reported.ShouldNotBeNull().Select(entry => entry.Key).ShouldBe(["k1", "k2"]);
        reported[0].RetentionOwner.ShouldBe("booking-1");
    }

    [Fact]
    public async Task A_reporting_purge_that_deletes_nothing_does_not_call_the_report()
    {
        // Arrange
        var called = false;

        // Act
        var result = await store.PurgeExpiredThroughReporting(
            Now,
            ownerTrackedScopePrefix: null,
            NoOwners,
            batchSize: 10,
            (_, _) =>
            {
                called = true;
                return ValueTask.CompletedTask;
            },
            ct);

        // Assert
        result.Purged.ShouldBe(0);
        called.ShouldBeFalse();
    }

    [Fact]
    public async Task Remove_deletes_one_entry_whatever_its_age_and_reports_whether_it_existed()
    {
        // Arrange
        RetentionEntries.Seed(store, "a.scope", "k1", Now.AddDays(1), owner: "booking-1");
        var operation = new IdempotencyOperation(IdempotencyScope.From("a.scope"), IdempotencyKey.From("k1"));

        // Act
        var first = await store.Remove(operation, ct);
        var second = await store.Remove(operation, ct);

        // Assert
        first.ShouldBeTrue();
        second.ShouldBeFalse();
        store.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Calls_are_recorded_and_hooks_fail_cancel_or_honour_the_token()
    {
        // Arrange
        var operation = new IdempotencyOperation(IdempotencyScope.From("a.scope"), IdempotencyKey.From("k1"));
        store.FailNext(IdempotencyStoreOperation.PurgeExpired, new InvalidOperationException("purge failed"));
        store.CancelNext(IdempotencyStoreOperation.Remove);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        // Act
        var purge = async () => await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, NoOwners, batchSize: 1, ct);
        var remove = async () => await store.Remove(operation, ct);
        var token = async () => await store.Remove(operation, cancelled.Token);

        // Assert
        await purge.ShouldThrow<InvalidOperationException>();
        await remove.ShouldThrow<OperationCanceledException>();
        await token.ShouldThrow<OperationCanceledException>();
        store.CallCount(IdempotencyStoreOperation.PurgeExpired).ShouldBe(1);
        store.CallCount(IdempotencyStoreOperation.Remove).ShouldBe(2);
    }

    [Fact]
    public async Task A_purge_refuses_invalid_arguments()
    {
        // Arrange
        var emptyBatch = async () => await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, NoOwners, batchSize: 0, ct);
        var badOwner = async () => await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, ["not valid!"], batchSize: 1, ct);
        var emptyPrefix = async () => await store.PurgeExpired(Now, ownerTrackedScopePrefix: "", NoOwners, batchSize: 1, ct);
        var blankScopePrefix = async () => await store.PurgeExpired(Now, ownerTrackedScopePrefix: null, NoOwners, batchSize: 1, ct, scopePrefix: " ");

        // Act, Assert
        await emptyBatch.ShouldThrow<ArgumentOutOfRangeException>();
        await badOwner.ShouldThrow<ArgumentException>();
        await emptyPrefix.ShouldThrow<ArgumentException>();
        await blankScopePrefix.ShouldThrow<ArgumentException>();
    }
}
