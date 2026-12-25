using Microsoft.Extensions.Time.Testing;
using SharedKernel.Testing.Idempotency;

namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>Verifies how the idempotent command runner claims, replays and rejects reuse of an idempotency key.</summary>
public sealed class IdempotentCommandRunnerTests
{
    private const string Fingerprint = "A1B2C3";
    private const string Owner = "booking-7";
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly IdempotencyOperation Operation = new(
        IdempotencyScope.From("payments.record-payment"), IdempotencyKey.From("0f8fad5b-d9cb-469f-a165-70867728950e"));
    private static readonly Guid CreatedId = CountingCommand.CreatedId;

    private readonly InMemoryIdempotencyStore store = new();
    private readonly FakeTimeProvider clock = new(Now);
    private readonly CountingCommand command = new();

    [Fact]
    public async Task First_use_runs_the_command_and_stores_its_outcome_for_the_retention_owner()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock);

        // Act
        var result = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBe(CreatedId);
        command.Runs.ShouldBe(1);
        var stored = await store.Get(Operation, TestContext.Current.CancellationToken);
        var entry = stored.ShouldNotBeNull();
        entry.State.ShouldBe(IdempotencyEntryState.Completed);
        entry.ResultFingerprint.ShouldBe($"{Fingerprint}:{CreatedId}");
        entry.RetentionOwner.ShouldBe(Owner);
    }

    [Fact]
    public async Task Repeated_request_replays_the_stored_outcome_without_running_the_command_again()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock);
        _ = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);

        // Act
        var replay = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);

        // Assert
        replay.Status.ShouldBe(ResultStatus.Ok);
        replay.Value.ShouldBe(CreatedId);
        command.Runs.ShouldBe(1);
        store.CallCount(IdempotencyStoreOperation.Complete).ShouldBe(1);
    }

    [Fact]
    public async Task Reusing_the_key_for_a_different_request_is_a_conflict()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock);
        _ = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);

        // Act
        var reuse = await runner.Execute(Operation, "D4E5F6", Owner, command.Run, TestContext.Current.CancellationToken);

        // Assert
        reuse.Status.ShouldBe(ResultStatus.Conflict);
        reuse.ShouldHaveErrorCode(ResultErrorCodes.Conflict);
        command.Runs.ShouldBe(1);
    }

    [Fact]
    public async Task Completed_entry_without_a_readable_outcome_is_a_conflict()
    {
        // Arrange
        store.Seed(new IdempotencyEntry(Operation, IdempotencyEntryState.Completed, Now, Now, $"{Fingerprint}:not-a-guid"));
        var runner = new IdempotentCommandRunner(store, clock);

        // Act
        var reuse = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);

        // Assert
        reuse.ShouldHaveErrorCode(ResultErrorCodes.Conflict);
        command.Runs.ShouldBe(0);
    }

    [Fact]
    public async Task Concurrent_first_use_lets_one_caller_run_and_tells_the_other_to_retry()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock);
        var release = new TaskCompletionSource();
        var owner = runner.Execute(Operation, Fingerprint, Owner, async ct =>
        {
            await release.Task.WaitAsync(ct);
            return await command.Run(ct);
        }, TestContext.Current.CancellationToken);

        // Act
        var loser = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);
        release.SetResult();
        var winner = await owner;

        // Assert
        loser.Status.ShouldBe(ResultStatus.Conflict);
        loser.ShouldHaveErrorCode(ResultErrorCodes.ConcurrencyConflict);
        winner.Value.ShouldBe(CreatedId);
        command.Runs.ShouldBe(1);
    }

    [Fact]
    public async Task Failed_command_keeps_the_claim_until_the_processing_timeout_lets_a_retry_run()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock) { ProcessingTimeout = TimeSpan.FromMinutes(1) };
        var failed = await runner.Execute(
            Operation, Fingerprint, Owner,
            _ => ValueTask.FromResult(Result.Conflict<Guid>("The booking is closed.")),
            TestContext.Current.CancellationToken);
        var duringClaim = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(1));

        // Act
        var retried = await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);

        // Assert
        failed.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("The booking is closed.");
        duringClaim.ShouldHaveErrorCode(ResultErrorCodes.ConcurrencyConflict);
        retried.Value.ShouldBe(CreatedId);
        command.Runs.ShouldBe(1);
        store.CallCount(IdempotencyStoreOperation.Complete).ShouldBe(1);
    }

    [Fact]
    public void Processing_timeout_defaults_to_five_minutes()
    {
        // Act
        var runner = new IdempotentCommandRunner(store, clock);

        // Assert
        runner.ProcessingTimeout.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Non_positive_processing_timeout_is_rejected()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock) { ProcessingTimeout = TimeSpan.Zero };

        // Act
        Func<Task> execute = async () => await runner.Execute(Operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);

        // Assert
        _ = await execute.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Request_fingerprint_must_be_nonblank(string fingerprint)
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock);

        // Act
        Func<Task> execute = async () => await runner.Execute(Operation, fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);
        var exception = await execute.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("requestFingerprint");
        command.Runs.ShouldBe(0);
    }

    [Fact]
    public async Task Request_fingerprint_must_not_contain_the_outcome_separator()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock);

        // Act
        Func<Task> execute = async () => await runner.Execute(Operation, "A1:B2", Owner, command.Run, TestContext.Current.CancellationToken);
        var exception = await execute.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("requestFingerprint");
        exception.Message.ShouldStartWith("The request fingerprint must not contain ':'.", StringComparison.Ordinal);
        command.Runs.ShouldBe(0);
    }

    [Fact]
    public async Task Operation_without_a_key_is_rejected()
    {
        // Arrange
        var runner = new IdempotentCommandRunner(store, clock);
        var operation = Operation with { Key = default };

        // Act
        Func<Task> execute = async () => await runner.Execute(operation, Fingerprint, Owner, command.Run, TestContext.Current.CancellationToken);
        var exception = await execute.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("operation");
        exception.Message.ShouldStartWith("The idempotency operation must have a scope and a key.", StringComparison.Ordinal);
        command.Runs.ShouldBe(0);
    }
}
