using Microsoft.AspNetCore.Http;
using SharedKernel.IntegrationTesting;
using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>
/// Verifies that the store's first connection to Redis has a budget of its own, apart from the 250 milliseconds of a decision, through
/// a relay in front of the real Redis server that holds the connection back.
/// </summary>
public sealed class RedisFirstConnectionTests(RedisServerFixture redis)
{
    private static readonly TimeSpan ConnectBudget = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task A_decision_during_a_slow_first_connection_waits_for_it_is_counted_in_redis_and_logs_no_outage()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await redis.GetConnectionString(ct);
        var keyPrefix = RedisReplicas.NewKeyPrefix();
        await using var inspection = await ConnectionMultiplexer.ConnectAsync(connectionString);
        await using var relay = new RedisRelay(connectionString, held: true, ConnectBudget);
        await using var replica = new RedisPolicyReplica(relay.ConnectionString, keyPrefix);
        await replica.Start(ct);
        var decision = replica.Send("203.0.113.9");

        // WHY: A negative observation: the decision must still be open after three decision budgets, and nothing signals that it is not
        // going to finish, so the test watches it for that long and stops watching as soon as it finishes early.
        _ = await Task.WhenAny(decision, Task.Delay(RedisSharedFixedWindowStore.CommandTimeout * 3, ct));
        var decidedBeforeTheConnection = decision.IsCompleted;
        var outagesBeforeTheConnection = replica.Outages.Count;

        // Act
        relay.Release();
        var response = await decision.WaitAsync(ConnectBudget, ct);

        // Assert
        decidedBeforeTheConnection.ShouldBeFalse("the first connection is not part of the 250 millisecond decision budget");
        outagesBeforeTheConnection.ShouldBe(0, "a store that was never reachable and is inside its connect budget is not an outage");
        response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        var server = inspection.GetServers().ShouldHaveSingleItem("the test server is one Redis instance");
        List<RedisKey> keys = [];
        await foreach (var counted in server.KeysAsync(pattern: keyPrefix + "*").WithCancellation(ct))
        {
            keys.Add(counted);
        }

        var key = keys.ShouldHaveSingleItem("the first decision is counted in Redis");
        var count = (long)await inspection.GetDatabase().StringGetAsync(key);
        count.ShouldBe(1);
        replica.Outages.ShouldBeEmpty("the store answered its first decision");
    }

    [Fact]
    public async Task Starting_the_host_starts_the_first_connection_before_any_decision()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await redis.GetConnectionString(ct);
        await using var relay = new RedisRelay(connectionString, held: true, ConnectBudget);
        await using var replica = new RedisPolicyReplica(relay.ConnectionString, RedisReplicas.NewKeyPrefix());

        // Act
        await replica.Start(ct);
        var connecting = await Eventually.Until(
            _ => Task.FromResult(relay.AcceptedConnections > 0 ? "connecting" : null),
            TimeSpan.FromSeconds(10),
            ct);

        // Assert
        connecting.ShouldBe("connecting", "the connection is under way before the first request arrives");
    }

    [Fact]
    public async Task A_host_with_redis_down_starts_without_waiting_and_falls_back_once_the_connect_budget_ends()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connectBudget = TimeSpan.FromSeconds(3);
        await using var replica = new RedisPolicyReplica(
            $"127.0.0.1:{LoopbackPort.GetFree()},connectTimeout={connectBudget.TotalMilliseconds}", RedisReplicas.NewKeyPrefix());
        var starting = TimeProvider.System.GetTimestamp();

        // Act
        await replica.Start(ct);
        var startup = TimeProvider.System.GetElapsedTime(starting);
        var first = await replica.Send("203.0.113.9");
        var second = await replica.Send("203.0.113.9");
        var third = await replica.Send("203.0.113.9");

        // Assert
        startup.ShouldBeLessThan(connectBudget, "the host does not wait for Redis to start");
        first.StatusCode.ShouldBe(StatusCodes.Status200OK, "the policy fails open on the process-local allowance");
        second.StatusCode.ShouldBe(StatusCodes.Status200OK);
        third.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "the process-local allowance still limits the client");
        replica.Outages.ShouldHaveSingleItem("an outage is reported once the connect budget ended without a connection");
    }

    [Fact]
    public async Task A_connected_store_that_stops_answering_is_reported_as_unavailable_within_the_decision_budget()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await redis.GetConnectionString(ct);
        await using var relay = new RedisRelay(connectionString, held: false, ConnectBudget);
        await using var host = new RedisStoreHost(relay.ConnectionString, RedisReplicas.NewKeyPrefix());
        var store = host.Store.ShouldNotBeNull();
        var answered = await store.Increment("visitors:client", 1, TimeSpan.FromMinutes(1), ct);
        relay.Hold();
        Func<Task> increment = async () => await store.Increment("visitors:client", 1, TimeSpan.FromMinutes(1), ct);
        var started = TimeProvider.System.GetTimestamp();

        // Act
        var unavailable = await increment.ShouldThrow<SharedFixedWindowStoreUnavailableException>();
        var waited = TimeProvider.System.GetElapsedTime(started);

        // Assert
        answered.Count.ShouldBe(1);
        unavailable.InnerException.ShouldBeOfType<TimeoutException>();
        waited.ShouldBeLessThan(TimeSpan.FromSeconds(10), "an established connection gets the decision budget, not the connect budget");
    }
}
