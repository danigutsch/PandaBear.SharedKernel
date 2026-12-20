namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the table lock that pauses inserts and the helpers that wait for blocked sessions.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that supplies the per-test database.</param>
public sealed class PostgreSqlTableInsertLockTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    private const string Table = "table_insert_lock_items";

    [Fact]
    public async Task An_insert_waits_for_the_lock_and_completes_after_the_commit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await PostgreSqlTableInsertLockTestsHelpers.CreateTable(DataSource, Table, ct);
        await using var tableLock = await TableInsertLock.Take(DataSource, [$"public.{Table}"], ct);

        // Act
        var insert = PostgreSqlTableInsertLockTestsHelpers.Insert(DataSource, Table, ct);
        await tableLock.WaitForWaiters(1, ct);
        var completedWhileLocked = insert.IsCompleted;
        await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, tableLock.ProcessId, ct);
        await tableLock.Commit(ct);
        await insert;

        // Assert
        completedWhileLocked.ShouldBeFalse();
        var count = await PostgreSqlTableInsertLockTestsHelpers.Count(DataSource, Table, ct);
        count.ShouldBe(1);
    }

    [Fact]
    public async Task Reads_are_not_blocked_by_the_lock()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await PostgreSqlTableInsertLockTestsHelpers.CreateTable(DataSource, Table, ct);
        await using var tableLock = await TableInsertLock.Take(DataSource, [Table], ct);

        // Act
        var count = await PostgreSqlTableInsertLockTestsHelpers.Count(DataSource, Table, ct);

        // Assert
        count.ShouldBe(0);
    }

    [Fact]
    public async Task Disposing_without_a_commit_releases_the_lock()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await PostgreSqlTableInsertLockTestsHelpers.CreateTable(DataSource, Table, ct);
        var tableLock = await TableInsertLock.Take(DataSource, [Table], ct);
        var insert = PostgreSqlTableInsertLockTestsHelpers.Insert(DataSource, Table, ct);
        await tableLock.WaitForWaiters(1, ct);

        // Act
        await tableLock.DisposeAsync();
        await insert;

        // Assert
        var count = await PostgreSqlTableInsertLockTestsHelpers.Count(DataSource, Table, ct);
        count.ShouldBe(1);
    }

    [Fact]
    public async Task Waiting_for_blocked_sessions_times_out_with_a_timeout_exception()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> waitForCount = async () => await PostgreSqlBlockedSessions.WaitForCount(DataSource, 1, ct, TimeSpan.FromMilliseconds(100));
        Func<Task> waitForProcess = async () => await PostgreSqlBlockedSessions.WaitForBlockedBy(DataSource, 0, ct, TimeSpan.FromMilliseconds(100));

        // Act & Assert
        await waitForCount.ShouldThrow<TimeoutException>();
        await waitForProcess.ShouldThrow<TimeoutException>();
    }

    [Fact]
    public async Task Waiting_for_blocked_sessions_propagates_cancellation_of_the_caller()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Func<Task> waitForCount = async () => await PostgreSqlBlockedSessions.WaitForCount(DataSource, 1, cancellation.Token);

        // Act & Assert
        await waitForCount.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public async Task Taking_the_lock_rejects_missing_empty_and_malformed_table_names()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> noTables = async () => await TableInsertLock.Take(DataSource, [], ct);
        Func<Task> emptyPart = async () => await TableInsertLock.Take(DataSource, ["public."], ct);
        Func<Task> nullTables = async () => await TableInsertLock.Take(DataSource, null!, ct);
        Func<Task> nullSource = async () => await TableInsertLock.Take(null!, [Table], ct);
        Func<Task> countBelowOne = async () => await PostgreSqlBlockedSessions.WaitForCount(DataSource, 0, ct);
        Func<Task> nonPositiveTimeout = async () => await PostgreSqlBlockedSessions.WaitForCount(DataSource, 1, ct, TimeSpan.Zero);

        // Act & Assert
        await noTables.ShouldThrow<ArgumentException>();
        await emptyPart.ShouldThrow<ArgumentException>();
        await nullTables.ShouldThrow<ArgumentNullException>();
        await nullSource.ShouldThrow<ArgumentNullException>();
        await countBelowOne.ShouldThrow<ArgumentOutOfRangeException>();
        await nonPositiveTimeout.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Taking_the_lock_on_a_missing_table_fails_and_releases_the_connection()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> take = async () => await TableInsertLock.Take(DataSource, ["public.no_such_table"], ct);

        // Act
        var failure = await take.ShouldThrow<PostgresException>();

        // Assert
        failure.SqlState.ShouldBe(PostgresErrorCodes.UndefinedTable);
    }
}
