using SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

namespace SharedKernel.Npgsql.Tests;

/// <summary>
/// Tests that the BFF session lock serializes the token refresh, exchange and sign-out of one session across instances, so a rotated
/// refresh token is never redeemed twice.
/// </summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that supplies the per-test database.</param>
public sealed class BffPostgreSqlUserSessionLockTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    private const string Purpose = "Synthetic.UserSession:";
    private static readonly TimeSpan WaitBudget = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_second_instance_waits_until_the_first_releases_the_session()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var secondSource = NpgsqlDataSource.Create(ConnectionString);
        var first = new PostgreSqlUserSessionLock(DataSource, Purpose);
        var second = new PostgreSqlUserSessionLock(secondSource, Purpose);
        var held = await first.Acquire("session-a", ct);
        var waiting = second.Acquire("session-a", ct).AsTask();
        await BlockedAdvisoryLocks.WaitForOne(DataSource, ct);
        var completedWhileHeld = waiting.IsCompleted;

        // Act
        await held.DisposeAsync();
        await using var acquired = await waiting.WaitAsync(WaitBudget, ct);

        // Assert
        completedWhileHeld.ShouldBeFalse();
        acquired.ShouldNotBeNull();
    }

    [Fact]
    public async Task Different_sessions_do_not_wait_for_each_other()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var secondSource = NpgsqlDataSource.Create(ConnectionString);
        var first = new PostgreSqlUserSessionLock(DataSource, Purpose);
        var second = new PostgreSqlUserSessionLock(secondSource, Purpose);
        await using var held = await first.Acquire("session-a", ct);

        // Act
        await using var other = await second.Acquire("session-b", ct).AsTask().WaitAsync(WaitBudget, ct);

        // Assert
        other.ShouldNotBeNull();
    }

    [Fact]
    public async Task The_same_session_under_a_different_purpose_is_a_different_lock()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var secondSource = NpgsqlDataSource.Create(ConnectionString);
        var first = new PostgreSqlUserSessionLock(DataSource, Purpose);
        var second = new PostgreSqlUserSessionLock(secondSource, "Other.UserSession:");
        await using var held = await first.Acquire("session-a", ct);

        // Act
        await using var other = await second.Acquire("session-a", ct).AsTask().WaitAsync(WaitBudget, ct);

        // Assert
        other.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_cancelled_wait_gives_up_without_taking_the_session()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var secondSource = NpgsqlDataSource.Create(ConnectionString);
        var first = new PostgreSqlUserSessionLock(DataSource, Purpose);
        var second = new PostgreSqlUserSessionLock(secondSource, Purpose);
        var held = await first.Acquire("session-a", ct);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var waiting = second.Acquire("session-a", cancellation.Token).AsTask();
        await BlockedAdvisoryLocks.WaitForOne(DataSource, ct);

        // Act
        await cancellation.CancelAsync();
        Func<Task> wait = async () => await waiting;
        _ = await wait.ShouldThrowAssignableTo<OperationCanceledException>();
        await held.DisposeAsync();
        await using var next = await first.Acquire("session-a", ct).AsTask().WaitAsync(WaitBudget, ct);

        // Assert
        next.ShouldNotBeNull();
    }

    [Fact]
    public async Task Releasing_twice_releases_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var secondSource = NpgsqlDataSource.Create(ConnectionString);
        var sessionLock = new PostgreSqlUserSessionLock(DataSource, Purpose);
        var held = await sessionLock.Acquire("session-a", ct);

        // Act
        await held.DisposeAsync();
        await held.DisposeAsync();
        await using var next = await new PostgreSqlUserSessionLock(secondSource, Purpose).Acquire("session-a", ct).AsTask().WaitAsync(WaitBudget, ct);

        // Assert
        next.ShouldNotBeNull();
    }

}
