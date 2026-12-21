using SharedKernel.Idempotency;
using SharedKernel.Testing.Idempotency;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the in-memory idempotency store, its claim rules and its failure, cancellation and conflict hooks.</summary>
public sealed class InMemoryIdempotencyStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly IdempotencyOperation Operation = new(
        IdempotencyScope.From("payments.record-payment"), IdempotencyKey.From("0f8fad5b-d9cb-469f-a165-70867728950e"));
    private static readonly IdempotencyOperation OtherOperation = new(
        IdempotencyScope.From("payments.record-payment"), IdempotencyKey.From("1f8fad5b-d9cb-469f-a165-70867728950e"));

    private readonly InMemoryIdempotencyStore store = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_first_start_wins_and_a_repeat_reports_the_started_entry()
    {
        // Arrange
        var first = await store.TryStart(Operation, Now, TimeSpan.FromMinutes(5), ct);

        // Act
        var repeat = await store.TryStart(Operation, Now.AddMinutes(1), TimeSpan.FromMinutes(5), ct);

        // Assert
        first.Started.ShouldBeTrue();
        repeat.Started.ShouldBeFalse();
        repeat.ExistingEntry.ShouldNotBeNull().State.ShouldBe(IdempotencyEntryState.Started);
    }

    [Fact]
    public async Task An_expired_started_entry_is_restarted_but_one_without_a_lock_duration_never_expires()
    {
        // Arrange
        await store.TryStart(Operation, Now, TimeSpan.FromMinutes(5), ct);
        await store.TryStart(OtherOperation, Now, lockDuration: null, ct);

        // Act
        var expired = await store.TryStart(Operation, Now.AddMinutes(6), TimeSpan.FromMinutes(5), ct);
        var unlimited = await store.TryStart(OtherOperation, Now.AddDays(30), lockDuration: null, ct);

        // Assert
        expired.Started.ShouldBeTrue();
        unlimited.Started.ShouldBeFalse();
    }

    [Fact]
    public async Task Complete_stores_a_completed_entry_that_keeps_the_start_time_and_retention_owner()
    {
        // Arrange
        await store.TryStart(Operation, Now, TimeSpan.FromMinutes(5), "booking-7", ct);

        // Act
        await store.Complete(Operation, Now.AddSeconds(2), "A1B2", ct);
        var repeat = await store.TryStart(Operation, Now.AddHours(1), TimeSpan.FromMinutes(5), ct);

        // Assert
        var stored = await store.Get(Operation, ct);
        var entry = stored.ShouldNotBeNull();
        entry.ShouldBe(new IdempotencyEntry(Operation, IdempotencyEntryState.Completed, Now, Now.AddSeconds(2), "A1B2") { RetentionOwner = "booking-7" });
        repeat.Started.ShouldBeFalse();
        store.CompletedCount.ShouldBe(1);
    }

    [Fact]
    public async Task Complete_without_a_start_stores_an_entry_started_at_the_completion_time()
    {
        // Arrange & Act
        await store.StageCompletion(Operation, Now, resultFingerprint: null, ct);

        // Assert
        store.Find(Operation).ShouldNotBeNull().StartedAt.ShouldBe(Now);
        store.Entries.ShouldHaveSingleItem();
        store.CallCount(IdempotencyStoreOperation.StageCompletion).ShouldBe(1);
    }

    [Fact]
    public async Task Calls_record_the_arguments_in_call_order()
    {
        // Arrange
        var lockDuration = TimeSpan.FromMinutes(5);

        // Act
        await store.TryStart(Operation, Now, lockDuration, "owner", ct);
        await store.Complete(Operation, Now.AddSeconds(1), "F1", ct);
        await store.Get(Operation, ct);

        // Assert
        store.Calls.ShouldBe(
        [
            new RecordedIdempotencyCall(IdempotencyStoreOperation.TryStart, Operation, Now, lockDuration, "owner", null, ct),
            new RecordedIdempotencyCall(IdempotencyStoreOperation.Complete, Operation, Now.AddSeconds(1), null, null, "F1", ct),
            new RecordedIdempotencyCall(IdempotencyStoreOperation.Get, Operation, null, null, null, null, ct),
        ]);
    }

    [Fact]
    public async Task Seed_stores_an_entry_without_recording_a_call()
    {
        // Arrange
        var entry = new IdempotencyEntry(Operation, IdempotencyEntryState.Completed, Now, Now, "F1");
        store.Seed(entry);

        // Act
        var start = await store.TryStart(Operation, Now.AddDays(1), TimeSpan.FromMinutes(5), ct);

        // Assert
        start.ExistingEntry.ShouldBe(entry);
        store.CallCount(IdempotencyStoreOperation.TryStart).ShouldBe(1);
        store.Calls.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task FailNext_throws_once_and_the_call_is_recorded_without_changing_state()
    {
        // Arrange
        var failure = new InvalidOperationException("complete failed");
        store.FailNext(IdempotencyStoreOperation.Complete, failure);
        await store.TryStart(Operation, Now, TimeSpan.FromMinutes(5), ct);

        // Act
        Func<Task> first = async () => await store.Complete(Operation, Now, null, ct).AsTask();
        var thrown = await first.ShouldThrow<InvalidOperationException>();
        await store.Complete(Operation, Now, null, ct);

        // Assert
        thrown.ShouldBeSameAs(failure);
        store.CallCount(IdempotencyStoreOperation.Complete).ShouldBe(2);
        store.CompletedCount.ShouldBe(1);
    }

    [Fact]
    public async Task FailAlways_throws_until_the_failures_are_cleared()
    {
        // Arrange
        store.FailAlways(IdempotencyStoreOperation.Get, new IOException("read failed"));
        Func<Task> read = async () => await store.Get(Operation, ct).AsTask();
        await read.ShouldThrow<IOException>();
        await read.ShouldThrow<IOException>();

        // Act
        store.ClearFailures();
        var entry = await store.Get(Operation, ct);

        // Assert
        entry.ShouldBeNull();
    }

    [Fact]
    public async Task A_cancelled_token_throws_before_any_state_changes()
    {
        // Arrange
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Func<Task> start = async () => await store.TryStart(Operation, Now, TimeSpan.FromMinutes(5), cancelled.Token).AsTask();

        // Act
        await start.ShouldThrow<OperationCanceledException>();

        // Assert
        store.Entries.ShouldBeEmpty();
        store.CallCount(IdempotencyStoreOperation.TryStart).ShouldBe(1);
    }

    [Fact]
    public async Task Cancel_hooks_throw_cancellation_although_the_token_is_not_cancelled()
    {
        // Arrange
        store.CancelNext(IdempotencyStoreOperation.TryStart);
        Func<Task> start = async () => await store.TryStart(Operation, Now, TimeSpan.FromMinutes(5), ct).AsTask();
        await start.ShouldThrow<OperationCanceledException>();
        var started = await store.TryStart(Operation, Now, TimeSpan.FromMinutes(5), ct);
        store.CancelAlways(IdempotencyStoreOperation.Get);
        Func<Task> read = async () => await store.Get(Operation, ct).AsTask();

        // Act
        await read.ShouldThrow<OperationCanceledException>();
        await read.ShouldThrow<OperationCanceledException>();

        // Assert
        started.Started.ShouldBeTrue();
    }

    [Fact]
    public async Task ConflictWith_reports_the_entry_even_when_its_lock_has_expired()
    {
        // Arrange
        var competing = new IdempotencyEntry(Operation, IdempotencyEntryState.Started, Now, null, null);
        store.ConflictWith(competing);

        // Act
        var start = await store.TryStart(Operation, Now.AddDays(1), TimeSpan.FromMinutes(5), ct);
        var other = await store.TryStart(OtherOperation, Now, TimeSpan.FromMinutes(5), ct);

        // Assert
        start.Started.ShouldBeFalse();
        start.ExistingEntry.ShouldBe(competing);
        other.Started.ShouldBeTrue();
    }

    [Theory]
    [InlineData(IdempotencyEntryState.Completed)]
    [InlineData(IdempotencyEntryState.Started)]
    public async Task ConflictNext_reports_an_entry_of_the_started_operation_once(IdempotencyEntryState state)
    {
        // Arrange
        store.ConflictNext(state);

        // Act
        var first = await store.TryStart(Operation, Now, lockDuration: null, ct);
        var second = await store.TryStart(OtherOperation, Now, lockDuration: null, ct);

        // Assert
        first.Started.ShouldBeFalse();
        first.ExistingEntry.ShouldNotBeNull().Operation.ShouldBe(Operation);
        first.ExistingEntry.State.ShouldBe(state);
        first.ExistingEntry.CompletedAt.HasValue.ShouldBe(state == IdempotencyEntryState.Completed);
        second.Started.ShouldBeTrue();
    }

    [Fact]
    public void Hooks_reject_undefined_arguments()
    {
        // Arrange & Act
        Action undefinedOperation = () => store.CancelNext((IdempotencyStoreOperation)99);
        Action undefinedState = () => store.ConflictNext((IdempotencyEntryState)99);
        Action nullException = () => store.FailNext(IdempotencyStoreOperation.Get, null!);
        Action nullEntry = () => store.Seed(null!);
        Action nullConflict = () => store.ConflictWith(null!);

        // Assert
        undefinedOperation.ShouldThrow<ArgumentOutOfRangeException>();
        undefinedState.ShouldThrow<ArgumentOutOfRangeException>();
        nullException.ShouldThrow<ArgumentNullException>();
        nullEntry.ShouldThrow<ArgumentNullException>();
        nullConflict.ShouldThrow<ArgumentNullException>();
    }
}
