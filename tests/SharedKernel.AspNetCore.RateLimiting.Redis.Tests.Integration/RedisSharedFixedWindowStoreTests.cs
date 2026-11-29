using SharedKernel.IntegrationTesting;
using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>Verifies the Redis store's script against a real Redis server.</summary>
public sealed class RedisSharedFixedWindowStoreTests(RedisServerFixture redis)
{
    [Fact]
    public async Task Concurrent_increments_from_two_replicas_are_counted_exactly_once_in_one_window()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var replicas = await RedisReplicas.Connect(await redis.GetConnectionString(ct));
        var window = TimeSpan.FromMinutes(1);

        // Act
        var counts = await Task.WhenAll(Enumerable.Range(0, 100)
            .Select(index => (index % 2 == 0 ? replicas.First : replicas.Second).Increment("visitors:client", 1, window, ct).AsTask()));

        // Assert
        counts.Select(static count => count.Count).Order().ToArray()
            .ShouldBe([.. Enumerable.Range(1, 100).Select(static count => (long)count)], "every increment gets a count of its own, none is lost or repeated");
        counts.ShouldAllSatisfy(count => count.ResetsIn.ShouldBeInRange(TimeSpan.FromMilliseconds(1), window));
    }

    [Fact]
    public async Task The_first_permit_starts_the_window_as_an_expiry_on_the_prefixed_key()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var replicas = await RedisReplicas.Connect(await redis.GetConnectionString(ct));
        var window = TimeSpan.FromSeconds(30);

        // Act
        var first = await replicas.First.Increment("visitors:client", 3, window, ct);
        var second = await replicas.Second.Increment("visitors:client", 2, window, ct);
        var expiry = await replicas.Inspection.KeyTimeToLiveAsync(replicas.KeyPrefix + "visitors:client");

        // Assert
        first.Count.ShouldBe(3, "the permits are added at once");
        second.Count.ShouldBe(5);
        expiry.ShouldNotBeNull("Redis removes the key when the window ends").ShouldBeInRange(TimeSpan.FromSeconds(25), window);
        second.ResetsIn.ShouldBeLessThanOrEqualTo(first.ResetsIn, "the second permit does not restart the window");
        replicas.Keys().ShouldBe([replicas.KeyPrefix + "visitors:client"], "the store writes one key per partition, under its prefix");
    }

    [Fact]
    public async Task A_key_left_without_an_expiry_gets_one()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var replicas = await RedisReplicas.Connect(await redis.GetConnectionString(ct));
        await replicas.Inspection.StringSetAsync(replicas.KeyPrefix + "visitors:client", 4);

        // Act
        var count = await replicas.First.Increment("visitors:client", 1, TimeSpan.FromSeconds(30), ct);
        var expiry = await replicas.Inspection.KeyTimeToLiveAsync(replicas.KeyPrefix + "visitors:client");

        // Assert
        count.Count.ShouldBe(5);
        expiry.ShouldNotBeNull("a key that would otherwise count forever gets the window as its expiry");
        count.ResetsIn.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task A_new_window_starts_counting_again_once_the_previous_one_expires()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var replicas = await RedisReplicas.Connect(await redis.GetConnectionString(ct));
        var window = TimeSpan.FromMilliseconds(300);
        var first = await replicas.First.Increment("visitors:client", 1, window, ct);
        var second = await replicas.Second.Increment("visitors:client", 1, window, ct);

        // Act
        var restarted = await Eventually.Until(
            async probeCt =>
            {
                var count = await replicas.First.Increment("visitors:client", 0, window, probeCt);
                return count.Count == 0 ? "restarted" : null;
            },
            TimeSpan.FromSeconds(10),
            ct);

        // Assert
        first.Count.ShouldBe(1);
        second.Count.ShouldBe(2);
        restarted.ShouldBe("restarted", "Redis removed the key when the window expired");
    }

    [Fact]
    public async Task The_store_validates_its_arguments()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var replicas = await RedisReplicas.Connect(await redis.GetConnectionString(ct));
        Func<Task> withoutKey = async () => await replicas.First.Increment(" ", 1, TimeSpan.FromSeconds(1), ct);
        Func<Task> withNegativePermits = async () => await replicas.First.Increment("key", -1, TimeSpan.FromSeconds(1), ct);
        Func<Task> withShortWindow = async () => await replicas.First.Increment("key", 1, TimeSpan.FromTicks(9_999), ct);

        // Act
        var keyMissing = await withoutKey.ShouldThrow<ArgumentException>();
        var permitsNegative = await withNegativePermits.ShouldThrow<ArgumentOutOfRangeException>();
        var windowTooShort = await withShortWindow.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        keyMissing.ParamName.ShouldBe("key");
        permitsNegative.ParamName.ShouldBe("permits");
        windowTooShort.ParamName.ShouldBe("window");
        replicas.Keys().ShouldBeEmpty("an invalid call never reaches Redis");
    }

    [Fact]
    public async Task A_canceled_wait_is_a_cancellation_and_not_an_outage()
    {
        // Arrange
        await using var replicas = await RedisReplicas.Connect(await redis.GetConnectionString(TestContext.Current.CancellationToken));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        Func<Task> increment = async () => await replicas.First.Increment("visitors:client", 1, TimeSpan.FromSeconds(1), canceled.Token);

        // Act
        var exception = await increment.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        exception.CancellationToken.ShouldBe(canceled.Token);
    }

    [Fact]
    public async Task A_key_that_holds_no_count_is_reported_as_an_unavailable_store()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var replicas = await RedisReplicas.Connect(await redis.GetConnectionString(ct));
        await replicas.Inspection.StringSetAsync(replicas.KeyPrefix + "visitors:client", "not a number");
        Func<Task> increment = async () => await replicas.First.Increment("visitors:client", 1, TimeSpan.FromSeconds(1), ct);

        // Act
        var exception = await increment.ShouldThrow<SharedFixedWindowStoreUnavailableException>();

        // Assert
        exception.InnerException.ShouldBeOfType<RedisServerException>("the caller falls back instead of failing the request");
    }
}
