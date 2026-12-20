using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharedKernel.Idempotency;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// PostgreSQL tests of two requests that start the same idempotent operation, each inside a transaction of its own: the request that
/// loses the race gets the stored entry and its transaction stays usable.
/// </summary>
/// <param name="fixture">Shared PostgreSQL fixture that supplies the isolated database.</param>
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class PostgreSqlAmbientIdempotencyTests(PostgreSqlFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(5);

    private PostgreSqlTestDatabaseLease? database;
    private NpgsqlDataSource? dataSource;

    private NpgsqlDataSource DataSource => dataSource ?? throw new InvalidOperationException("The database is not initialized.");

    /// <summary>Leases an isolated database and creates the schema.</summary>
    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        database = await fixture.CreateIsolatedDatabase(ct);
        dataSource = database.CreateDataSource(nameof(PostgreSqlAmbientIdempotencyTests));
        await using var context = AmbientIdempotencyDbContext.Create(DataSource);
        await context.Database.EnsureCreatedAsync(ct);
    }

    /// <summary>Releases the data source and the database.</summary>
    public async ValueTask DisposeAsync()
    {
        if (dataSource is not null)
        {
            await dataSource.DisposeAsync();
        }

        if (database is not null)
        {
            await database.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(AmbientTransactionKind.Context)]
    [InlineData(AmbientTransactionKind.ContextWithoutSavepoints)]
    [InlineData(AmbientTransactionKind.Enlisted)]
    public async Task The_request_that_loses_the_race_gets_the_started_entry_and_can_commit_its_own_work(AmbientTransactionKind kind)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        var recordId = Guid.CreateVersion7();
        await using var winner = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        await using var loser = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        loser.StageRecord(recordId);
        var won = await winner.Store.TryStart(operation, StartedAt, LockDuration, ct);

        // Act
        var losing = loser.Store.TryStart(operation, StartedAt.AddSeconds(1), LockDuration, ct).AsTask();
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, winner.ProcessId, ct);
        await winner.Commit(ct);
        var lost = await losing;
        await loser.Commit(ct);

        // Assert
        won.Started.ShouldBeTrue();
        lost.Started.ShouldBeFalse();
        var entry = lost.ExistingEntry.ShouldNotBeNull();
        entry.State.ShouldBe(IdempotencyEntryState.Started);
        entry.StartedAt.ShouldBe(StartedAt);
        await using var read = AmbientIdempotencyDbContext.Create(DataSource);
        var recordIds = await read.Set<FirstMessagingBusinessRecord>().Select(record => record.Id).ToListAsync(ct);
        recordIds.ShouldBe([recordId]);
    }

    [Theory]
    [InlineData(AmbientTransactionKind.Context)]
    [InlineData(AmbientTransactionKind.ContextWithoutSavepoints)]
    [InlineData(AmbientTransactionKind.Enlisted)]
    public async Task The_request_that_loses_the_race_gets_the_completed_entry_when_the_winner_finished_in_its_transaction(AmbientTransactionKind kind)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        await using var winner = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        await using var loser = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        await winner.Store.TryStart(operation, StartedAt, LockDuration, ct);

        // Act
        var losing = loser.Store.TryStart(operation, StartedAt.AddSeconds(1), LockDuration, ct).AsTask();
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, winner.ProcessId, ct);
        await winner.Store.StageCompletion(operation, StartedAt.AddSeconds(2), "fingerprint", ct);
        await winner.Commit(ct);
        var lost = await losing;

        // Assert
        lost.Started.ShouldBeFalse();
        var entry = lost.ExistingEntry.ShouldNotBeNull();
        entry.State.ShouldBe(IdempotencyEntryState.Completed);
        entry.ResultFingerprint.ShouldBe("fingerprint");
    }

    [Theory]
    [InlineData(AmbientTransactionKind.Context)]
    [InlineData(AmbientTransactionKind.ContextWithoutSavepoints)]
    [InlineData(AmbientTransactionKind.Enlisted)]
    public async Task The_waiting_request_starts_the_operation_when_the_first_one_rolls_back(AmbientTransactionKind kind)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        await using var first = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        await using var second = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        await first.Store.TryStart(operation, StartedAt, LockDuration, ct);

        // Act
        var waiting = second.Store.TryStart(operation, StartedAt.AddSeconds(1), LockDuration, ct).AsTask();
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, first.ProcessId, ct);
        await first.Rollback(ct);
        var started = await waiting;
        await second.Store.StageCompletion(operation, StartedAt.AddSeconds(2), "second", ct);
        await second.Commit(ct);

        // Assert
        started.Started.ShouldBeTrue();
        await using var reader = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        var stored = await reader.Store.Get(operation, ct);
        stored.ShouldNotBeNull().ResultFingerprint.ShouldBe("second");
    }

    [Theory]
    [InlineData(AmbientTransactionKind.Context)]
    [InlineData(AmbientTransactionKind.ContextWithoutSavepoints)]
    [InlineData(AmbientTransactionKind.Enlisted)]
    public async Task The_request_that_loses_the_race_to_restart_an_expired_entry_gets_the_stored_entry_and_can_commit(AmbientTransactionKind kind)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        await using (var abandoned = await AmbientIdempotencyCaller.Open(DataSource, kind, ct))
        {
            await abandoned.Store.TryStart(operation, StartedAt.AddHours(-1), LockDuration, ct);
            await abandoned.Commit(ct);
        }

        var recordId = Guid.CreateVersion7();
        await using var winner = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        await using var loser = await AmbientIdempotencyCaller.Open(DataSource, kind, ct);
        loser.StageRecord(recordId);
        var won = await winner.Store.TryStart(operation, StartedAt, LockDuration, ct);

        // Act
        var losing = loser.Store.TryStart(operation, StartedAt.AddSeconds(1), LockDuration, ct).AsTask();
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, winner.ProcessId, ct);
        await winner.Store.StageCompletion(operation, StartedAt.AddSeconds(2), "fingerprint", ct);
        await winner.Commit(ct);
        var lost = await losing;
        await loser.Commit(ct);

        // Assert
        won.Started.ShouldBeTrue();
        lost.Started.ShouldBeFalse();
        var entry = lost.ExistingEntry.ShouldNotBeNull();
        entry.State.ShouldBe(IdempotencyEntryState.Completed);
        entry.ResultFingerprint.ShouldBe("fingerprint");
        await using var read = AmbientIdempotencyDbContext.Create(DataSource);
        var recordIds = await read.Set<FirstMessagingBusinessRecord>().Select(record => record.Id).ToListAsync(ct);
        recordIds.ShouldBe([recordId]);
    }

    [Fact]
    public async Task The_request_that_loses_the_race_inside_a_transaction_scope_gets_the_started_entry_and_can_commit_its_own_work()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        var recordId = Guid.CreateVersion7();
        await using var winner = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct);
        await winner.Store.TryStart(operation, StartedAt, LockDuration, ct);

        // Act
        var losing = AmbientIdempotencyCaller.StartInTransactionScope(DataSource, operation, StartedAt.AddSeconds(1), LockDuration, recordId, ct);
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, winner.ProcessId, ct);
        await winner.Commit(ct);
        var lost = await losing;

        // Assert
        lost.Started.ShouldBeFalse();
        lost.ExistingEntry.ShouldNotBeNull().StartedAt.ShouldBe(StartedAt);
        await using var read = AmbientIdempotencyDbContext.Create(DataSource);
        var recordIds = await read.Set<FirstMessagingBusinessRecord>().Select(record => record.Id).ToListAsync(ct);
        recordIds.ShouldBe([recordId]);
    }

    [Fact]
    public async Task A_conflict_in_the_callers_own_staged_work_propagates_instead_of_reporting_a_lost_restart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        await using (var abandoned = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct))
        {
            await abandoned.Store.TryStart(operation, StartedAt.AddHours(-1), LockDuration, ct);
            await abandoned.Commit(ct);
        }

        await using var caller = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct);
        caller.StageRemovalOfMissingRecord(Guid.CreateVersion7());

        // Act
        Func<Task> start = async () => await caller.Store.TryStart(operation, StartedAt, LockDuration, ct);
        var thrown = await start.ShouldThrow<DbUpdateConcurrencyException>();

        // Assert
        thrown.Entries.ShouldHaveSingleItem().Entity.ShouldBeOfType<FirstMessagingBusinessRecord>();
    }

    [Fact]
    public async Task A_restart_fails_when_the_expired_entry_is_deleted_at_the_same_time()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        await using (var abandoned = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct))
        {
            await abandoned.Store.TryStart(operation, StartedAt.AddHours(-1), LockDuration, ct);
            await abandoned.Commit(ct);
        }

        await using var purge = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct);
        await using var caller = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct);
        await purge.DeleteEntries(ct);

        // Act
        var restart = caller.Store.TryStart(operation, StartedAt, LockDuration, ct).AsTask();
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, purge.ProcessId, ct);
        await purge.Commit(ct);
        Func<Task> lost = async () => await restart;
        var thrown = await lost.ShouldThrow<InvalidOperationException>();

        // Assert
        thrown.Message.ShouldContain("no longer exists", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_snapshot_transaction_that_cannot_see_the_winner_gets_the_failed_save_and_stays_usable()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var operation = IdempotencyOperationTestFactory.Create();
        await using var winner = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct);
        await using var loser = await AmbientIdempotencyCaller.Open(DataSource, AmbientTransactionKind.Context, ct, IsolationLevel.RepeatableRead);
        await winner.Store.TryStart(operation, StartedAt, LockDuration, ct);

        // Act
        var losing = loser.Store.TryStart(operation, StartedAt.AddSeconds(1), LockDuration, ct).AsTask();
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, winner.ProcessId, ct);
        await winner.Commit(ct);
        Func<Task> lost = async () => await losing;
        var thrown = await lost.ShouldThrow<DbUpdateException>();
        await loser.Commit(ct);

        // Assert
        thrown.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }
}
