using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>Tests the remote-IP policy that spends one allowance across replicas through the rate-limiting middleware.</summary>
public sealed class SharedRemoteIpFixedWindowPolicyTests
{
    [Fact]
    public async Task Replicas_sharing_a_store_admit_a_client_up_to_one_allowance_and_then_say_when_to_retry()
    {
        // Arrange
        var store = new InMemorySharedFixedWindowStore { ResetsIn = TimeSpan.FromSeconds(29.2) };
        await using var firstReplica = new SharedPolicyHost(store);
        await using var secondReplica = new SharedPolicyHost(store);
        var first = await firstReplica.Send("203.0.113.9");
        var second = await secondReplica.Send("203.0.113.9");

        // Act
        var third = await firstReplica.Send("203.0.113.9");
        var otherClient = await secondReplica.Send("198.51.100.7");

        // Assert
        first.StatusCode.ShouldBe(StatusCodes.Status200OK);
        second.StatusCode.ShouldBe(StatusCodes.Status200OK, "the second replica spends from the same allowance");
        third.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "the two replicas together spent the client's allowance");
        third.Headers.RetryAfter.ToString().ShouldBe("30", "the shared window's reset time, rounded up to whole seconds");
        otherClient.StatusCode.ShouldBe(StatusCodes.Status200OK, "each client has an allowance of its own");
        store.Increments.ShouldBe(4, "every decision is taken by the store; synchronous attempts defer to it");
    }

    [Fact]
    public async Task Store_keys_hold_a_digest_of_the_client_address_and_never_the_address()
    {
        // Arrange
        var store = new InMemorySharedFixedWindowStore();
        await using var host = new SharedPolicyHost(store, permitLimit: 10);

        // Act
        await host.Send("203.0.113.9");
        await host.Send("::ffff:203.0.113.9");
        await host.Send("2001:db8::1");
        await host.Send(null);

        // Assert
        var keys = store.Keys;
        keys.Count.ShouldBe(4);
        keys.ShouldAllSatisfy(static key => key.ShouldMatch("^visitors:[0-9a-f]{32}$", "a key is the policy and a 128-bit hex digest"));
        keys.ShouldAllSatisfy(static key =>
        {
            key.ShouldNotContain("203.0.113.9", "a key never holds an IPv4 address");
            key.ShouldNotContain("2001:db8", "a key never holds an IPv6 address");
            key.ShouldNotContain("local", "a key never holds the partition of a request without an address");
        });
        keys[1].ShouldBe(keys[0], "an IPv4-mapped IPv6 address counts as its IPv4 address");
        keys.Distinct(StringComparer.Ordinal).Count().ShouldBe(3, "different addresses count apart");
    }

    [Fact]
    public async Task Without_a_store_each_replica_enforces_the_allowance_alone_and_says_so_once()
    {
        // Arrange
        await using var firstReplica = new SharedPolicyHost(store: null);
        await using var secondReplica = new SharedPolicyHost(store: null);
        await firstReplica.Send("203.0.113.9");
        await firstReplica.Send("203.0.113.9");

        // Act
        var thirdOnFirst = await firstReplica.Send("203.0.113.9");
        var firstOnSecond = await secondReplica.Send("203.0.113.9");

        // Assert
        thirdOnFirst.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "each process still limits the client");
        firstOnSecond.StatusCode.ShouldBe(StatusCodes.Status200OK, "without a store the replicas do not share the allowance");
        var record = firstReplica.Logger.Records.ShouldHaveSingleItem("the process-local policy is reported once, not per request");
        record.EventId.Id.ShouldBe(RateLimitingTelemetry.SharedStoreNotConfiguredEventId);
        record.Level.ShouldBe(LogLevel.Warning, "outside Development a process-local allowance is a deployment risk");
    }

    [Fact]
    public async Task An_unavailable_store_keeps_each_replica_limiting_with_the_process_local_window()
    {
        // Arrange
        var store = new InMemorySharedFixedWindowStore { Available = false };
        await using var host = new SharedPolicyHost(store);
        await host.Send("203.0.113.9");
        await host.Send("203.0.113.9");

        // Act
        var third = await host.Send("203.0.113.9");

        // Assert
        third.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "the fallback window has the same limit");
        third.Headers.RetryAfter.ToString().ShouldNotBeEmpty("the fallback window says when to retry");
        host.Meters.Measurements.Where(static measurement => measurement.Instrument == RateLimitingTelemetry.SharedStoreFallbacksCounterName)
            .Count().ShouldBe(3, "every fallback decision is counted");
        host.Logger.Records.ShouldHaveSingleItem().EventId.Id.ShouldBe(RateLimitingTelemetry.SharedStoreUnavailableEventId);
    }

    [Fact]
    public async Task A_host_that_did_not_register_shared_rate_limiting_fails_with_the_registration_to_add()
    {
        // Arrange
        await using var host = new SharedPolicyHost(new InMemorySharedFixedWindowStore(), registerSharedRateLimiting: false);

        // Act
        Func<Task> send = async () => await host.Send("203.0.113.9");
        var exception = await send.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(nameof(SharedFixedWindowRateLimitingServiceCollectionExtensions.AddSharedFixedWindowRateLimiting), StringComparison.Ordinal);
        exception.Message.ShouldContain(SharedPolicyHost.PolicyName, StringComparison.Ordinal);
    }

    [Fact]
    public void The_policy_rejects_with_429_and_validates_its_arguments()
    {
        // Arrange
        var options = new RateLimiterOptions();
        Action withoutOptions = () => AspNetCoreRateLimitingExtensions.AddSharedRemoteIpFixedWindowPolicy(null!, "visitors", 1, TimeSpan.FromMinutes(1));
        Action withoutPolicy = () => options.AddSharedRemoteIpFixedWindowPolicy(" ", 1, TimeSpan.FromMinutes(1));
        Action withoutPermits = () => options.AddSharedRemoteIpFixedWindowPolicy("visitors", 0, TimeSpan.FromMinutes(1));
        Action withoutWindow = () => options.AddSharedRemoteIpFixedWindowPolicy("visitors", 1, TimeSpan.FromTicks(9_999));

        // Act
        var returned = options.AddSharedRemoteIpFixedWindowPolicy("visitors", 1, TimeSpan.FromMinutes(1));
        var optionsMissing = withoutOptions.ShouldThrow<ArgumentNullException>();
        var policyMissing = withoutPolicy.ShouldThrow<ArgumentException>();
        var permitsMissing = withoutPermits.ShouldThrow<ArgumentOutOfRangeException>();
        var windowTooShort = withoutWindow.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        returned.ShouldBeSameAs(options);
        options.RejectionStatusCode.ShouldBe(StatusCodes.Status429TooManyRequests);
        optionsMissing.ParamName.ShouldBe("options");
        policyMissing.ParamName.ShouldBe("policyName");
        permitsMissing.ParamName.ShouldBe("permitLimit");
        windowTooShort.ParamName.ShouldBe("window");
    }

    [Fact]
    public void Registering_shared_rate_limiting_twice_adds_one_telemetry_and_requires_services()
    {
        // Arrange
        var services = new ServiceCollection();
        Action withoutServices = () => SharedFixedWindowRateLimitingServiceCollectionExtensions.AddSharedFixedWindowRateLimiting(null!);

        // Act
        var returned = services.AddSharedFixedWindowRateLimiting().AddSharedFixedWindowRateLimiting();
        var servicesMissing = withoutServices.ShouldThrow<ArgumentNullException>();

        // Assert
        returned.ShouldBeSameAs(services);
        services.Where(static descriptor => descriptor.ServiceType == typeof(SharedFixedWindowTelemetry)).ShouldHaveSingleItem();
        servicesMissing.ParamName.ShouldBe("services");
    }
}
