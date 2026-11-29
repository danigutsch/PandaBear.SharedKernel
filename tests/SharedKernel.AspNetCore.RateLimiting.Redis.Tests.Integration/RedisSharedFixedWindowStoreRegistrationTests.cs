using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>Tests what the Redis store registration adds to a host, and how the store reports a Redis that does not answer.</summary>
public sealed class RedisSharedFixedWindowStoreRegistrationTests
{
    [Fact]
    public async Task Without_a_connection_string_the_host_has_no_store_and_its_policies_stay_process_local()
    {
        // Arrange
        await using var host = new RedisStoreHost(connectionString: null);

        // Act
        var store = host.Store;
        var telemetry = host.Services.GetService<SharedFixedWindowTelemetry>();

        // Assert
        store.ShouldBeNull("a host without the connection string, such as a test host, keeps process-local allowances");
        telemetry.ShouldNotBeNull("the shared policies still report that they are process-local");
    }

    [Fact]
    public async Task A_configured_store_fails_fast_and_adds_no_health_check()
    {
        // Arrange
        await using var host = new RedisStoreHost("127.0.0.1:1,connectTimeout=200", configure: static builder => builder.Services.AddHealthChecks());

        // Act
        var store = host.Store.ShouldBeOfType<RedisSharedFixedWindowStore>();

        // Assert
        var options = store.Options.ShouldNotBeNull();
        options.AbortOnConnectFail.ShouldBeFalse("the client keeps reconnecting after Redis fails");
        options.BacklogPolicy.ShouldBeSameAs(BacklogPolicy.FailFast, "a command fails at once while Redis is disconnected instead of waiting in a backlog");
        host.HealthCheckNames.ShouldBeEmpty("a Redis outage degrades the quotas instead of taking every replica out of service");
    }

    [Fact]
    public async Task An_unreachable_store_is_reported_as_unavailable()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new RedisStoreHost("127.0.0.1:1,connectTimeout=200");
        var store = host.Store.ShouldNotBeNull();
        Func<Task> increment = async () => await store.Increment("visitors:client", 1, TimeSpan.FromMinutes(1), ct);

        // Act
        var unavailable = await increment.ShouldThrow<SharedFixedWindowStoreUnavailableException>();

        // Assert
        var translated = unavailable.InnerException is RedisException or TimeoutException;
        translated.ShouldBeTrue("a connection failure or a missed deadline is an outage the caller falls back from");
    }

    [Fact]
    public async Task A_first_connection_that_never_completes_is_reported_as_unavailable_when_its_connect_budget_ends()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var silent = new SilentServer();
        await using var host = new RedisStoreHost($"127.0.0.1:{silent.Port},connectTimeout=1000");
        var store = host.Store.ShouldNotBeNull();
        Func<Task> increment = async () => await store.Increment("visitors:client", 1, TimeSpan.FromMinutes(1), ct);
        var started = TimeProvider.System.GetTimestamp();

        // Act
        var unavailable = await increment.ShouldThrow<SharedFixedWindowStoreUnavailableException>();
        var waited = TimeProvider.System.GetElapsedTime(started);

        // Assert
        var translated = unavailable.InnerException is RedisException or TimeoutException;
        translated.ShouldBeTrue("a first connection that misses its budget is an outage the caller falls back from");
        waited.ShouldBeGreaterThan(TimeSpan.FromMilliseconds(750), "the first connection gets its connect budget, not the decision budget");
        waited.ShouldBeLessThan(TimeSpan.FromSeconds(30), "the wait ends with the connect budget");
    }

    [Fact]
    public void The_registration_validates_its_arguments()
    {
        // Arrange
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        Action withoutBuilder = () => RedisSharedFixedWindowStoreExtensions.AddRedisSharedFixedWindowStore<HostApplicationBuilder>(null!, "cache", "app:");
        Action withoutConnectionName = () => builder.AddRedisSharedFixedWindowStore(" ", "app:");
        Action withoutKeyPrefix = () => builder.AddRedisSharedFixedWindowStore("cache", "");

        // Act
        var builderMissing = withoutBuilder.ShouldThrow<ArgumentNullException>();
        var connectionNameMissing = withoutConnectionName.ShouldThrow<ArgumentException>();
        var keyPrefixMissing = withoutKeyPrefix.ShouldThrow<ArgumentException>();

        // Assert
        builderMissing.ParamName.ShouldBe("builder");
        connectionNameMissing.ParamName.ShouldBe("connectionName");
        keyPrefixMissing.ParamName.ShouldBe("keyPrefix");
    }
}
