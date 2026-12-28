using System.Net;
using System.Net.Sockets;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Integration;

/// <summary>Tests how the listener connects, catches up, reconnects and stops.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that supplies the per-test database.</param>
public sealed class PostgreSqlChangeListenerTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    [Fact]
    public async Task The_first_connect_sends_a_catch_up_to_a_subscriber_that_subscribed_before_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var meters = new SingleMeterFactory();

        // Act
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct, meters, "jobs");
        var received = await scenario.Received(1, ct);

        // Assert
        received.ShouldBe(["catch-up"]);
        scenario.Logged("ChangeListenerConnected").ShouldBe(["Information 3201 ChannelCount=2"]);
        meters.Total("sharedkernel.changesignals.catchups").ShouldBe(1);
    }

    [Fact]
    public async Task A_notice_on_each_channel_becomes_a_signal_of_that_channel_and_is_counted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var meters = new SingleMeterFactory();
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct, meters, "jobs");

        // Act
        _ = await scenario.Run("SELECT pg_notify('jobs', '42');", ct);
        _ = await scenario.Run("SELECT pg_notify('jobs', '');", ct);
        _ = await scenario.Run("SELECT pg_notify('unheard', 'x');", ct);
        await scenario.End(ct);
        var received = await scenario.Received(4, ct);

        // Assert
        received.ShouldBe(["catch-up", "jobs:42", "jobs", "runs:end"]);
        meters.Total("sharedkernel.changesignals.notices[sharedkernel.changesignals.channel=jobs]").ShouldBe(2);
        meters.Total("sharedkernel.changesignals.notices[sharedkernel.changesignals.channel=runs]").ShouldBe(1);
    }

    [Fact]
    public async Task A_terminated_connection_is_replaced_and_every_reconnect_sends_a_catch_up()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var meters = new SingleMeterFactory();
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct, meters);

        // Act
        var firstEnded = await scenario.TerminateListenerConnection(ct);
        _ = await scenario.Received(2, ct);
        var secondEnded = await scenario.TerminateListenerConnection(ct);
        _ = await scenario.Received(3, ct);
        await scenario.End(ct);
        var received = await scenario.Received(4, ct);

        // Assert
        firstEnded.ShouldBe(1);
        secondEnded.ShouldBe(1);
        received.ShouldBe(["catch-up", "catch-up", "catch-up", "runs:end"]);
        scenario.Logged("ChangeListenerDisconnected").ShouldBe(
        [
            "Warning 3202 ErrorType=Npgsql.PostgresException, SqlState=57P01, Attempt=1",
            "Warning 3202 ErrorType=Npgsql.PostgresException, SqlState=57P01, Attempt=1",
        ]);
        meters.Total("sharedkernel.changesignals.reconnects[error.type=Npgsql.PostgresException]").ShouldBe(2);
        meters.Total("sharedkernel.changesignals.catchups").ShouldBe(3);
        scenario.Listener.ExecuteTask!.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_a_database_the_listener_keeps_trying_with_a_jittered_backoff_and_never_fails()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        int closedPort;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            closedPort = ((IPEndPoint)probe.LocalEndpoint).Port;
        }

        var time = new RecordingTimeProvider(elapsing: 3);

        // Act
        await using var scenario = await ChangeListenerScenario.WithoutDatabase((DataSource, ConnectionString), closedPort, time, ct);
        var delays = await time.Parked(ct);
        var running = !scenario.Listener.ExecuteTask!.IsCompleted;
        await scenario.Listener.StopAsync(ct);

        // Assert
        delays.ShouldBe(
        [
            TimeSpan.FromMilliseconds(75),
            TimeSpan.FromMilliseconds(150),
            TimeSpan.FromMilliseconds(225),
            TimeSpan.FromMilliseconds(225),
        ]);
        running.ShouldBeTrue();
        scenario.Listener.ExecuteTask.IsCompletedSuccessfully.ShouldBeTrue();
        scenario.Logged("ChangeListenerDisconnected").Count.ShouldBe(4);
        scenario.Logged("ChangeListenerDisconnected")[3].ShouldBe("Warning 3202 ErrorType=Npgsql.NpgsqlException, SqlState=none, Attempt=4");
        scenario.Logged("ChangeListenerConnected").ShouldBeEmpty();
        scenario.Logger.Records.ShouldNotContain(static record =>
            record.Exception is not null
            || record.Message.Contains(ChangeListenerScenario.UnusedPassword, StringComparison.Ordinal)
            || record.State.Any(static property => $"{property.Value}".Contains(ChangeListenerScenario.UnusedPassword, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Stopping_the_host_ends_a_connected_listener_without_a_failure_or_a_log_record()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);

        // Act
        await scenario.Listener.StopAsync(ct);

        // Assert
        scenario.Listener.ExecuteTask!.IsCompletedSuccessfully.ShouldBeTrue();
        scenario.Logged("ChangeListenerDisconnected").ShouldBeEmpty();
    }
}
