using Npgsql;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Tests what the reconnect loop of the listener decides, on a connection without a database and a clock that the test moves.</summary>
public sealed class PostgreSqlChangeListenerReconnectTests
{
    private const string Connected = "ChangeListenerConnected";
    private const string Disconnected = "ChangeListenerDisconnected";
    private const string CatchUps = "sharedkernel.changesignals.catchups 1";

    [Fact]
    public async Task The_first_connect_publishes_one_catch_up_counts_it_and_waits_with_the_timeout_of_the_options()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();

        // Act
        await scenario.Start(ct);
        await scenario.Waiting(1, ct);
        var received = await scenario.Received(ct);

        // Assert
        received.ShouldBe(["catch-up"]);
        scenario.Counted().ShouldBe([CatchUps]);
        scenario.Logged(Connected).ShouldBe(["Information 3201 ChannelCount=2"]);
        scenario.Logged(Disconnected).ShouldBeEmpty();
        scenario.Connection.Journal.ShouldBe(["open", "wait 00:00:07"]);
        scenario.Time.Delays().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_notice_becomes_a_signal_of_its_channel_with_its_payload_as_the_key_and_is_counted_by_channel()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        await scenario.Start(ct);
        await scenario.Waiting(1, ct);

        // Act
        scenario.Connection.Notify("jobs", "42");
        scenario.Connection.Notify("jobs", string.Empty);
        scenario.Connection.Notify("runs", "end");
        var received = await scenario.Received(ct);

        // Assert
        received.ShouldBe(["catch-up", "jobs:42", "jobs", "runs:end"]);
        scenario.Counted().ShouldBe(
        [
            CatchUps,
            "sharedkernel.changesignals.notices[sharedkernel.changesignals.channel=jobs] 1",
            "sharedkernel.changesignals.notices[sharedkernel.changesignals.channel=jobs] 1",
            "sharedkernel.changesignals.notices[sharedkernel.changesignals.channel=runs] 1",
        ]);
    }

    [Fact]
    public async Task A_wait_that_ends_without_a_notice_is_followed_by_the_next_wait_on_the_same_connection()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        await scenario.Start(ct);
        await scenario.Waiting(1, ct);

        // Act
        scenario.Connection.TimeOut();
        await scenario.Waiting(2, ct);
        scenario.Connection.TimeOut();
        await scenario.Waiting(3, ct);

        // Assert
        scenario.Connection.Journal.ShouldBe(["open", "wait 00:00:07", "wait 00:00:07", "wait 00:00:07"]);
        scenario.Counted().ShouldBe([CatchUps], "a timeout is not a failure");
        scenario.Logged(Disconnected).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_open_is_counted_and_logged_without_its_message_and_tried_again_after_the_delay()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        scenario.Connection.OpenFails(new TimeoutException("Host=db.invalid;Password=not-a-secret"));

        // Act
        await scenario.Start(ct);
        var delays = await scenario.Delaying(1, ct);
        var journalDuringTheDelay = scenario.Connection.Journal;
        var countedDuringTheDelay = scenario.Counted();
        scenario.Time.Elapse();
        await scenario.Waiting(1, ct);
        var received = await scenario.Received(ct);

        // Assert
        delays.ShouldBe([TimeSpan.FromMilliseconds(75)]);
        journalDuringTheDelay.ShouldBe(["open", "close"], "the listener does not try again before the delay elapsed");
        countedDuringTheDelay.ShouldBe(["sharedkernel.changesignals.reconnects[error.type=System.TimeoutException] 1"]);
        scenario.Logged(Disconnected).ShouldBe(["Warning 3202 ErrorType=System.TimeoutException, SqlState=none, Attempt=1, RetryDelay=00:00:00.0750000"]);
        scenario.Logger.Records.ShouldNotContain(static record => record.Exception is not null || record.Message.Contains("db.invalid", StringComparison.Ordinal));
        scenario.Connection.Journal.ShouldBe(["open", "close", "open", "wait 00:00:07"]);
        received.ShouldBe(["catch-up"]);
        scenario.Counted().ShouldBe(["sharedkernel.changesignals.reconnects[error.type=System.TimeoutException] 1", CatchUps]);
    }

    [Fact]
    public async Task A_failure_reported_by_the_database_is_logged_with_its_error_code()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        scenario.Connection.OpenFails(new PostgresException("the database system is shutting down", "FATAL", "FATAL", "57P03"));

        // Act
        await scenario.Start(ct);
        _ = await scenario.Delaying(1, ct);

        // Assert
        scenario.Logged(Disconnected).ShouldBe(["Warning 3202 ErrorType=Npgsql.PostgresException, SqlState=57P03, Attempt=1, RetryDelay=00:00:00.0750000"]);
        scenario.Counted().ShouldBe(["sharedkernel.changesignals.reconnects[error.type=Npgsql.PostgresException] 1"]);
    }

    [Fact]
    public async Task The_delay_doubles_with_every_failure_in_a_row_up_to_the_longest_delay()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            scenario.Connection.OpenFails(new TimeoutException());
        }

        // Act
        await scenario.Start(ct);
        for (var delay = 1; delay < 4; delay++)
        {
            _ = await scenario.Delaying(delay, ct);
            scenario.Time.Elapse();
        }

        var delays = await scenario.Delaying(4, ct);

        // Assert
        delays.ShouldBe(
        [
            TimeSpan.FromMilliseconds(75),
            TimeSpan.FromMilliseconds(150),
            TimeSpan.FromMilliseconds(225),
            TimeSpan.FromMilliseconds(225),
        ]);
        scenario.Logged(Disconnected).ShouldBe(
        [
            "Warning 3202 ErrorType=System.TimeoutException, SqlState=none, Attempt=1, RetryDelay=00:00:00.0750000",
            "Warning 3202 ErrorType=System.TimeoutException, SqlState=none, Attempt=2, RetryDelay=00:00:00.1500000",
            "Warning 3202 ErrorType=System.TimeoutException, SqlState=none, Attempt=3, RetryDelay=00:00:00.2250000",
            "Warning 3202 ErrorType=System.TimeoutException, SqlState=none, Attempt=4, RetryDelay=00:00:00.2250000",
        ]);
        scenario.Connection.Journal.ShouldBe(["open", "close", "open", "close", "open", "close", "open", "close"]);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(0.5, 75)]
    [InlineData(1, 50)]
    public async Task The_jitter_of_the_caller_takes_up_to_half_off_a_delay_and_is_drawn_once_for_each(double random, int expectedMilliseconds)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var drawn = 0;
        await using var scenario = ReconnectScenario.Stopped(() =>
        {
            drawn++;
            return random;
        });
        scenario.Connection.OpenFails(new TimeoutException());

        // Act
        await scenario.Start(ct);
        var delays = await scenario.Delaying(1, ct);

        // Assert
        delays.ShouldBe([TimeSpan.FromMilliseconds(expectedMilliseconds)]);
        drawn.ShouldBe(1);
    }

    [Fact]
    public async Task Without_a_jitter_of_the_caller_a_delay_lies_between_half_of_the_exact_delay_and_all_of_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped(jitterRandom: null);
        scenario.Connection.OpenFails(new TimeoutException());
        scenario.Connection.OpenFails(new TimeoutException());

        // Act
        await scenario.Start(ct);
        _ = await scenario.Delaying(1, ct);
        scenario.Time.Elapse();
        var delays = await scenario.Delaying(2, ct);

        // Assert
        delays.ShouldHaveCount(2);
        delays[0].ShouldBeInRange(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100));
        delays[1].ShouldBeInRange(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task A_successful_connect_resets_the_backoff_so_the_next_failure_waits_the_first_delay_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        scenario.Connection.OpenFails(new TimeoutException());
        scenario.Connection.OpenFails(new TimeoutException());
        await scenario.Start(ct);
        _ = await scenario.Delaying(1, ct);
        scenario.Time.Elapse();
        _ = await scenario.Delaying(2, ct);
        scenario.Time.Elapse();
        await scenario.Waiting(1, ct);

        // Act
        scenario.Connection.Lose(new IOException());
        var delays = await scenario.Delaying(3, ct);

        // Assert
        delays.ShouldBe([TimeSpan.FromMilliseconds(75), TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(75)]);
        scenario.Logged(Disconnected).ShouldBe(
        [
            "Warning 3202 ErrorType=System.TimeoutException, SqlState=none, Attempt=1, RetryDelay=00:00:00.0750000",
            "Warning 3202 ErrorType=System.TimeoutException, SqlState=none, Attempt=2, RetryDelay=00:00:00.1500000",
            "Warning 3202 ErrorType=System.IO.IOException, SqlState=none, Attempt=1, RetryDelay=00:00:00.0750000",
        ]);
    }

    [Fact]
    public async Task A_lost_connection_is_closed_and_replaced_and_the_reconnect_publishes_a_catch_up_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        await scenario.Start(ct);
        await scenario.Waiting(1, ct);

        // Act
        scenario.Connection.Lose(new IOException());
        _ = await scenario.Delaying(1, ct);
        scenario.Time.Elapse();
        await scenario.Waiting(2, ct);
        scenario.Connection.Notify("runs", "7");
        var received = await scenario.Received(ct);

        // Assert
        received.ShouldBe(["catch-up", "catch-up", "runs:7"]);
        scenario.Connection.Journal.ShouldBe(["open", "wait 00:00:07", "close", "open", "wait 00:00:07"]);
        scenario.Counted().ShouldBe(
        [
            CatchUps,
            "sharedkernel.changesignals.reconnects[error.type=System.IO.IOException] 1",
            CatchUps,
            "sharedkernel.changesignals.notices[sharedkernel.changesignals.channel=runs] 1",
        ]);
        scenario.Logged(Connected).ShouldBe(["Information 3201 ChannelCount=2", "Information 3201 ChannelCount=2"]);
        scenario.Listener.ExecuteTask!.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task Stopping_during_an_attempt_to_open_ends_the_listener_without_a_reconnect()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        scenario.Connection.OpenHangs();
        await scenario.Start(ct);
        await scenario.Opening(1, ct);

        // Act
        await scenario.Listener.StopAsync(ct);

        // Assert
        scenario.Listener.ExecuteTask!.IsCompletedSuccessfully.ShouldBeTrue();
        scenario.Connection.Journal.ShouldBe(["open", "close"]);
        scenario.Counted().ShouldBeEmpty();
        scenario.Logger.Records.ShouldBeEmpty();
        scenario.Time.Delays().ShouldBeEmpty();
    }

    [Fact]
    public async Task Stopping_during_a_wait_for_notices_ends_the_listener_without_a_reconnect()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        await scenario.Start(ct);
        await scenario.Waiting(1, ct);

        // Act
        await scenario.Listener.StopAsync(ct);

        // Assert
        scenario.Listener.ExecuteTask!.IsCompletedSuccessfully.ShouldBeTrue();
        scenario.Connection.Journal.ShouldBe(["open", "wait 00:00:07", "close"]);
        scenario.Counted().ShouldBe([CatchUps]);
        scenario.Logged(Disconnected).ShouldBeEmpty();
        scenario.Time.Delays().ShouldBeEmpty();
    }

    [Fact]
    public async Task Stopping_during_the_delay_ends_the_listener_without_another_attempt_or_reconnect()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = ReconnectScenario.Stopped();
        scenario.Connection.OpenFails(new TimeoutException());
        await scenario.Start(ct);
        _ = await scenario.Delaying(1, ct);

        // Act
        await scenario.Listener.StopAsync(ct);

        // Assert
        scenario.Listener.ExecuteTask!.IsCompletedSuccessfully.ShouldBeTrue();
        scenario.Connection.Journal.ShouldBe(["open", "close"], "a stopped listener does not open again");
        scenario.Counted().ShouldBe(["sharedkernel.changesignals.reconnects[error.type=System.TimeoutException] 1"], "only the failure before the stop is counted");
        scenario.Logged(Disconnected).ShouldHaveCount(1);
        scenario.Time.Delays().ShouldHaveCount(1);
    }

    [Theory]
    [InlineData(typeof(OutOfMemoryException))]
    [InlineData(typeof(StackOverflowException))]
    [InlineData(typeof(ThreadAbortException))]
    public async Task A_failure_that_a_process_does_not_survive_escapes_the_listener_and_is_not_a_reconnect(Type type)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var failure = (Exception)Activator.CreateInstance(type, nonPublic: true)!;
        await using var scenario = ReconnectScenario.Stopped();
        scenario.Connection.OpenFails(failure);
        Func<Task> run = async () => await scenario.Ended(ct);

        // Act
        await scenario.Start(ct);
        var escaped = await run.ShouldThrowAssignableTo<Exception>();

        // Assert
        escaped.ShouldBeSameAs(failure);
        scenario.Connection.Journal.ShouldBe(["open", "close"]);
        scenario.Counted().ShouldBeEmpty();
        scenario.Logger.Records.ShouldBeEmpty();
        scenario.Time.Delays().ShouldBeEmpty();
    }

    [Fact]
    public async Task Disposing_the_listener_disposes_its_connection()
    {
        // Arrange
        var scenario = ReconnectScenario.Stopped();

        // Act
        await scenario.DisposeAsync();

        // Assert
        scenario.Connection.Journal.ShouldBe(["dispose"]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(int.MaxValue - 1, int.MaxValue)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void The_count_of_failures_grows_by_one_and_stays_at_the_largest_number(int failures, int expected)
    {
        // Act
        var next = PostgreSqlChangeListener.NextFailureCount(failures);

        // Assert
        next.ShouldBe(expected);
    }
}
