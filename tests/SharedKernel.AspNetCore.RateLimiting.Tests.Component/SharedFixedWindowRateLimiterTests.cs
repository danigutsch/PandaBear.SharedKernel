using System.Diagnostics;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>Tests the partition limiter that spends a shared allowance and falls back to a process-local window.</summary>
public sealed class SharedFixedWindowRateLimiterTests
{
    [Fact]
    public async Task Admits_requests_until_the_shared_count_passes_the_limit_and_reports_when_the_window_resets()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore { ResetsIn = TimeSpan.FromSeconds(42) };
        await using var limiter = probe.CreateLimiter(store, permitLimit: 2);

        // Act
        using var first = await limiter.AcquireAsync(1, ct);
        using var second = await limiter.AcquireAsync(1, ct);
        using var third = await limiter.AcquireAsync(1, ct);

        // Assert
        first.IsAcquired.ShouldBeTrue("the first permit of the window is within the limit");
        second.IsAcquired.ShouldBeTrue("the second permit reaches the limit");
        third.IsAcquired.ShouldBeFalse("the third permit passes the limit");
        var reportsRetryAfter = third.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter);
        reportsRetryAfter.ShouldBeTrue("a refusal says when the window resets");
        retryAfter.ShouldBe(TimeSpan.FromSeconds(42));
        third.MetadataNames.ShouldHaveSingleItem().ShouldBe(MetadataName.RetryAfter.Name);
        first.MetadataNames.ShouldBeEmpty("an admission carries no metadata");
        probe.FallbackPolicies.ShouldBeEmpty("the store answered every decision");
    }

    [Fact]
    public async Task Replicas_sharing_a_store_spend_one_allowance_per_partition()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore();
        await using var firstReplica = probe.CreateLimiter(store, permitLimit: 2);
        await using var secondReplica = probe.CreateLimiter(store, permitLimit: 2);
        await using var secondReplicaOtherPartition = probe.CreateLimiter(store, permitLimit: 2, storeKey: "other-visitor");
        using var firstLease = await firstReplica.AcquireAsync(1, ct);
        using var secondLease = await firstReplica.AcquireAsync(1, ct);

        // Act
        using var exhausted = await secondReplica.AcquireAsync(1, ct);
        using var otherPartition = await secondReplicaOtherPartition.AcquireAsync(1, ct);

        // Assert
        firstLease.IsAcquired.ShouldBeTrue();
        secondLease.IsAcquired.ShouldBeTrue();
        exhausted.IsAcquired.ShouldBeFalse("the other replica already spent the partition's allowance");
        otherPartition.IsAcquired.ShouldBeTrue("each partition has an allowance of its own");
    }

    [Fact]
    public async Task Synchronous_attempts_defer_to_the_asynchronous_shared_decision()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore();
        await using var limiter = probe.CreateLimiter(store, permitLimit: 2);

        // Act
        using var lease = limiter.AttemptAcquire(1);

        // Assert
        lease.IsAcquired.ShouldBeFalse("a refusal sends the rate-limiting middleware on to AcquireAsync");
        lease.MetadataNames.ShouldBeEmpty("a deferral is no rejection, so it says nothing about when to retry");
        var reportsRetryAfter = lease.TryGetMetadata(MetadataName.RetryAfter.Name, out _);
        reportsRetryAfter.ShouldBeFalse();
        store.Increments.ShouldBe(0, "a synchronous attempt never waits for the store");
    }

    [Fact]
    public async Task An_unavailable_store_falls_back_to_the_process_local_window_and_counts_each_fallback()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore { Available = false };
        await using var limiter = probe.CreateLimiter(store, permitLimit: 2);

        // Act
        using var first = await limiter.AcquireAsync(1, ct);
        using var second = await limiter.AcquireAsync(1, ct);
        using var third = await limiter.AcquireAsync(1, ct);

        // Assert
        first.IsAcquired.ShouldBeTrue();
        second.IsAcquired.ShouldBeTrue();
        third.IsAcquired.ShouldBeFalse("the process-local window has the same limit");
        var reportsRetryAfter = third.TryGetMetadata(MetadataName.RetryAfter, out _);
        reportsRetryAfter.ShouldBeTrue("the process-local window says when to retry too");
        probe.FallbackPolicies.ShouldBe([SharedFixedWindowProbe.PolicyName, SharedFixedWindowProbe.PolicyName, SharedFixedWindowProbe.PolicyName]);
        var warning = probe.Logger.Records.ShouldHaveSingleItem("an outage is logged once, not once per decision");
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.EventId.Id.ShouldBe(RateLimitingTelemetry.SharedStoreUnavailableEventId);
        warning.Message.ShouldContain(SharedFixedWindowProbe.PolicyName, StringComparison.Ordinal);
        warning.Message.ShouldContain(typeof(TimeoutException).FullName!, StringComparison.Ordinal);
        warning.Exception.ShouldBeNull("the store failure can carry the store address, so only its type is logged");
    }

    [Fact]
    public async Task A_recovered_store_is_reported_once_and_shared_counts_resume()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore { Available = false };
        await using var limiter = probe.CreateLimiter(store, permitLimit: 2);
        using var duringOutage = await limiter.AcquireAsync(1, ct);
        store.Available = true;

        // Act
        using var first = await limiter.AcquireAsync(1, ct);
        using var second = await limiter.AcquireAsync(1, ct);
        using var third = await limiter.AcquireAsync(1, ct);

        // Assert
        duringOutage.IsAcquired.ShouldBeTrue();
        first.IsAcquired.ShouldBeTrue();
        second.IsAcquired.ShouldBeTrue("the shared window counts from the store, not from the fallback");
        third.IsAcquired.ShouldBeFalse();
        store.Increments.ShouldBe(3);
        probe.FallbackPolicies.ShouldHaveSingleItem();
        var records = probe.Logger.Records;
        records.Select(static record => record.EventId.Id).ShouldBe([RateLimitingTelemetry.SharedStoreUnavailableEventId, RateLimitingTelemetry.SharedStoreRestoredEventId]);
        records[1].Level.ShouldBe(LogLevel.Information);
        records[1].Message.ShouldContain(SharedFixedWindowProbe.PolicyName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_process_local_window_follows_the_partition_replenisher()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore();

        // Act
        await using var limiter = probe.CreateLimiter(store, permitLimit: 2);

        // Assert
        limiter.IsAutoReplenishing.ShouldBeFalse("the partitioned limiter replenishes the process-local window");
        limiter.ReplenishmentPeriod.ShouldBe(TimeSpan.FromMinutes(1));
        limiter.IdleDuration.ShouldNotBeNull("an unused partition may be evicted; its shared count stays in the store");
        limiter.GetStatistics().ShouldNotBeNull().CurrentAvailablePermits.ShouldBe(2);
    }

    [Fact]
    public async Task Replenishing_restores_the_process_local_window_once_it_is_over()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore { Available = false };
        var window = TimeSpan.FromMilliseconds(1);
        await using var limiter = new SharedFixedWindowRateLimiter("visitors", "visitor", 1, window, store, probe.Telemetry);
        var created = Stopwatch.GetTimestamp();
        using var spent = await limiter.AcquireAsync(1, ct);

        // WHY: The fallback is the framework's FixedWindowRateLimiter, which reads Stopwatch time and takes no TimeProvider, so the
        // window can only end in real time: poll the same clock until the window that started with the limiter is over.
        while (Stopwatch.GetElapsedTime(created) <= window * 2)
        {
            await Task.Delay(1, ct);
        }

        // Act
        var replenished = limiter.TryReplenish();

        // Assert
        spent.IsAcquired.ShouldBeTrue();
        replenished.ShouldBeTrue("the partitioned limiter drives the fallback window");
        limiter.GetStatistics().ShouldNotBeNull().CurrentAvailablePermits.ShouldBe(1, "a new fallback window starts with the full allowance");
    }

    [Fact]
    public async Task A_partition_waiting_for_the_store_is_never_idle()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var probe = new SharedFixedWindowProbe();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new InMemorySharedFixedWindowStore { Gate = gate.Task };
        await using var limiter = probe.CreateLimiter(store, permitLimit: 2);
        var pending = limiter.AcquireAsync(1, ct);

        // Act
        var idleWhileWaiting = limiter.IdleDuration;
        gate.SetResult();
        using var lease = await pending;
        var idleAfterwards = limiter.IdleDuration;

        // Assert
        idleWhileWaiting.ShouldBeNull("the partitioned limiter must not evict and dispose a partition while a decision waits for the store");
        idleAfterwards.ShouldNotBeNull();
        lease.IsAcquired.ShouldBeTrue();
    }

    [Fact]
    public async Task Requests_for_zero_permits_report_whether_a_permit_is_left()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore();
        await using var limiter = probe.CreateLimiter(store, permitLimit: 1);
        using var beforeSpending = await limiter.AcquireAsync(0, ct);
        using var spent = await limiter.AcquireAsync(1, ct);

        // Act
        using var afterSpending = await limiter.AcquireAsync(0, ct);

        // Assert
        beforeSpending.IsAcquired.ShouldBeTrue("a permit is left before the first one is spent");
        spent.IsAcquired.ShouldBeTrue();
        afterSpending.IsAcquired.ShouldBeFalse("no permit is left once the limit is reached");
    }

    [Fact]
    public async Task A_request_for_more_permits_than_the_limit_is_rejected_as_an_argument()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore();
        await using var limiter = probe.CreateLimiter(store, permitLimit: 2);

        // Act
        Func<Task> acquire = async () => await limiter.AcquireAsync(3, TestContext.Current.CancellationToken);
        var exception = await acquire.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("permitCount");
        store.Increments.ShouldBe(0);
    }

    [Fact]
    public void A_limiter_validates_its_arguments()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var store = new InMemorySharedFixedWindowStore();
        var window = TimeSpan.FromMinutes(1);
        Action withoutStore = () => _ = new SharedFixedWindowRateLimiter("visitors", "visitor", 2, window, null!, probe.Telemetry);
        Action withoutTelemetry = () => _ = new SharedFixedWindowRateLimiter("visitors", "visitor", 2, window, store, null!);
        Action withoutPolicy = () => _ = new SharedFixedWindowRateLimiter(" ", "visitor", 2, window, store, probe.Telemetry);
        Action withoutKey = () => _ = new SharedFixedWindowRateLimiter("visitors", "", 2, window, store, probe.Telemetry);
        Action withoutPermits = () => _ = new SharedFixedWindowRateLimiter("visitors", "visitor", 0, window, store, probe.Telemetry);
        Action withoutWindow = () => _ = new SharedFixedWindowRateLimiter("visitors", "visitor", 2, TimeSpan.FromTicks(9_999), store, probe.Telemetry);

        // Act
        var storeMissing = withoutStore.ShouldThrow<ArgumentNullException>();
        var telemetryMissing = withoutTelemetry.ShouldThrow<ArgumentNullException>();
        var policyMissing = withoutPolicy.ShouldThrow<ArgumentException>();
        var keyMissing = withoutKey.ShouldThrow<ArgumentException>();
        var permitsMissing = withoutPermits.ShouldThrow<ArgumentOutOfRangeException>();
        var windowTooShort = withoutWindow.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        storeMissing.ParamName.ShouldBe("store");
        telemetryMissing.ParamName.ShouldBe("telemetry");
        policyMissing.ParamName.ShouldBe("policyName");
        keyMissing.ParamName.ShouldBe("storeKey");
        permitsMissing.ParamName.ShouldBe("permitLimit");
        windowTooShort.ParamName.ShouldBe("window", "a store window is counted in whole milliseconds");
    }

    [Fact]
    public void Disposing_a_limiter_releases_its_process_local_window()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var limiter = probe.CreateLimiter(new InMemorySharedFixedWindowStore(), permitLimit: 2);
        Action readStatistics = () => limiter.GetStatistics();

        // Act
        limiter.Dispose();

        // Assert
        readStatistics.ShouldThrow<ObjectDisposedException>("disposing releases the process-local window");
    }

    [Fact]
    public async Task Disposing_a_limiter_asynchronously_releases_its_process_local_window()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var limiter = probe.CreateLimiter(new InMemorySharedFixedWindowStore(), permitLimit: 2);
        Action readStatistics = () => limiter.GetStatistics();

        // Act
        await limiter.DisposeAsync();

        // Assert
        readStatistics.ShouldThrow<ObjectDisposedException>("disposing asynchronously releases the process-local window");
    }
}
